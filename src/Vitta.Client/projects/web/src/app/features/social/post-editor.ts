import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, ElementRef, inject, input, OnInit, output, signal } from '@angular/core';
import { catchError, debounceTime, map, Observable, of, Subject, switchMap } from 'rxjs';
import {
  AuthService, canShareOnWhatsApp, isEditablePost, PostArtVariant, problemMessage, SOCIAL_CHANNEL_LABELS, SOCIAL_CHANNELS, SOCIAL_LIMITS,
  SOCIAL_STATUS_LABELS, SOCIAL_TOPIC_LABELS, SocialApi, SocialChannel, SocialPostDto, SocialPostInput,
  SocialTopicKind, StockPhotoDto,
} from '@vitta/core';
import { Icon } from '../../shared/icon';
import { Sheet } from '../../shared/sheet';
import { ToastService } from '../../shared/toast.service';
import { shareOnWhatsApp, whatsAppPostText } from '../../shared/whatsapp';
import { PhotoPicker } from './photo-picker';

/** "2026-12-07T10:00" (horário local do navegador) a partir de um ISO. */
export function toLocalInput(iso: string): string {
  const d = new Date(iso);
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

/**
 * Editor do post: prévia da arte ao vivo, textos, data e redes. Aprovar, desaprovar, refazer com IA, descartar e
 * tentar de novo conforme o status e o perfil (assistente prepara; corretor/admin aprovam).
 */
@Component({
  selector: 'vt-post-editor',
  imports: [Icon, Sheet, DatePipe, PhotoPicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './post-editor.html',
  styleUrl: './post-editor.scss',
})
export class PostEditor implements OnInit {
  private readonly api = inject(SocialApi);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);
  private readonly destroyRef = inject(DestroyRef);

  /** Post existente; nulo = novo post (com data sugerida). */
  readonly post = input<SocialPostDto | null>(null);
  readonly suggestedDate = input<string | null>(null);
  /** Novo post a partir de uma data especial do calendário (ex.: "Feliz Natal"). */
  readonly suggestedHeadline = input<string | null>(null);
  readonly suggestedTopic = input<string | null>(null);
  /** Data especial sem IA: legenda pronta para o corretor ajustar. */
  readonly suggestedCaption = input<string | null>(null);
  readonly defaultChannels = input<SocialChannel[]>(['Instagram', 'Facebook', 'GoogleBusiness']);
  readonly closed = output<void>();
  /** Abrir a fila de envio para os clientes (#33). */
  readonly sendToClients = output<SocialPostDto>();
  /** Algo mudou no servidor: a lista recarrega. */
  readonly changed = output<void>();

  protected readonly limits = SOCIAL_LIMITS;
  protected readonly channels = SOCIAL_CHANNELS;
  protected readonly channelLabels = SOCIAL_CHANNEL_LABELS;
  protected readonly statusLabels = SOCIAL_STATUS_LABELS;
  protected readonly topicLabels = SOCIAL_TOPIC_LABELS;
  protected readonly topicKinds: SocialTopicKind[] = ['InsuranceType', 'Insurer', 'General', 'SpecialDate'];

  protected readonly current = signal<SocialPostDto | null>(null);
  protected readonly headline = signal('');
  protected readonly subtitle = signal('');
  protected readonly caption = signal('');
  protected readonly googleSummary = signal('');
  protected readonly hashtags = signal('');
  protected readonly topicKind = signal<SocialTopicKind>('General');
  protected readonly topicLabel = signal('');
  protected readonly scheduledFor = signal('');
  protected readonly selectedChannels = signal<SocialChannel[]>([]);
  protected readonly dirty = signal(false);

  protected readonly variant = signal<PostArtVariant>('Feed');
  protected readonly artUrl = signal<string | null>(null);
  protected readonly busy = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly instruction = signal('');
  protected readonly showRewrite = signal(false);
  protected readonly preview = signal<'instagram' | 'google' | null>(null);

  protected readonly showPhotos = signal(false);
  /** IA no plano da corretora; sem ela, só a foto pode ser trocada. */
  protected readonly aiEnabled = this.auth.hasModule('SocialAi');

  protected readonly isNew = computed(() => this.current() === null);
  protected readonly status = computed(() => this.current()?.status ?? 'Draft');
  protected readonly editable = computed(() => this.isNew() || isEditablePost(this.status()));
  /** Botões do topo: post editável com o mínimo preenchido, ou já enviado (vira cópia). */
  protected readonly canRefresh = computed(() => (this.isNew()
    ? !!(this.headline().trim() && this.caption().trim() && this.topicLabel().trim() && this.selectedChannels().length)
    : this.status() !== 'Discarded' && this.status() !== 'Publishing'));
  protected readonly canApprove = computed(() => this.auth.role() === 'Admin' || this.auth.role() === 'Broker');
  protected readonly hasFailures = computed(() => this.current()?.targets.some(t => t.status === 'Failed') ?? false);
  protected readonly title = computed(() => (this.isNew() ? 'Novo post' : `Post · ${this.statusLabels[this.status()]}`));

  private readonly artRequests = new Subject<void>();

  /** Banco de onde veio a foto, pelo link da página (crédito no editor). */
  protected photoSource(url: string | null | undefined): string {
    return url?.includes('pixabay.com') ? 'Pixabay' : 'Pexels';
  }

  constructor() {
    // A prévia da arte acompanha título/subtítulo/assunto (com pausa para não pedir a cada tecla).
    this.artRequests.pipe(
      debounceTime(400),
      switchMap(() => (this.dirty() || this.isNew()
        ? this.api.previewArt(this.headline() || 'Título do post', this.subtitle() || null, this.topicLabel() || null, this.variant(),
          this.current()?.id ?? null)
        : this.api.art(this.current()!.id, this.variant())
      ).pipe(catchError(() => of(null)))), // uma falha não pode encerrar a prévia
    ).subscribe(blob => (blob ? this.setArt(blob) : this.artUrl.set(null)));
    this.destroyRef.onDestroy(() => {
      const url = this.artUrl();
      if (url) {
        URL.revokeObjectURL(url);
      }
    });
    effect(() => {
      this.variant();
      this.artRequests.next();
    });
  }

  ngOnInit(): void {
    const p = this.post();
    if (p) {
      this.apply(p);
    } else {
      this.scheduledFor.set(this.suggestedDate() ?? toLocalInput(new Date(Date.now() + 86400000).toISOString()));
      this.selectedChannels.set(this.defaultChannels());
      if (this.suggestedHeadline()) {
        this.headline.set(this.suggestedHeadline()!);
        this.topicLabel.set(this.suggestedTopic() ?? this.suggestedHeadline()!);
        if (this.suggestedCaption()) {
          this.caption.set(this.suggestedCaption()!);
          this.topicKind.set('SpecialDate');
        }
        this.artRequests.next();
      }
    }
  }

  private apply(p: SocialPostDto): void {
    this.current.set(p);
    this.headline.set(p.headline);
    this.subtitle.set(p.subtitle ?? '');
    this.caption.set(p.caption);
    this.googleSummary.set(p.googleSummary ?? '');
    this.hashtags.set(p.hashtags.join(' '));
    this.topicKind.set(p.topicKind);
    this.topicLabel.set(p.topicLabel);
    this.scheduledFor.set(toLocalInput(p.scheduledFor));
    this.selectedChannels.set(p.targets.map(t => t.channel));
    this.dirty.set(false);
    this.artRequests.next();
  }

  private setArt(blob: Blob): void {
    const old = this.artUrl();
    this.artUrl.set(URL.createObjectURL(blob));
    if (old) {
      URL.revokeObjectURL(old);
    }
  }

  protected edit(field: 'headline' | 'subtitle' | 'caption' | 'googleSummary' | 'hashtags' | 'topicLabel' | 'scheduledFor', event: Event): void {
    this[field].set((event.target as HTMLInputElement).value);
    this.dirty.set(true);
    if (field === 'headline' || field === 'subtitle' || field === 'topicLabel') {
      this.artRequests.next();
    }
  }

  protected setKind(kind: SocialTopicKind): void {
    this.topicKind.set(kind);
    this.dirty.set(true);
  }

  protected toggleChannel(channel: SocialChannel): void {
    this.selectedChannels.update(list => (list.includes(channel) ? list.filter(c => c !== channel) : [...list, channel]));
    this.dirty.set(true);
  }

  private input(): SocialPostInput {
    return {
      scheduledFor: new Date(this.scheduledFor()).toISOString(),
      topicKind: this.topicKind(),
      topicLabel: this.topicLabel().trim(),
      insurerId: this.topicKind() === 'Insurer' ? this.current()?.insurerId ?? null : null,
      headline: this.headline().trim(),
      subtitle: this.subtitle().trim() || null,
      caption: this.caption().trim(),
      googleSummary: this.googleSummary().trim() || null,
      hashtags: this.hashtags().split(/[\s,;]+/).filter(Boolean),
      channels: this.selectedChannels(),
    };
  }

  protected save(thenApprove = false): void {
    if (this.status() === 'Approved' && !thenApprove
      && !confirm('Salvar a alteração tira a aprovação: o post volta para rascunho e precisa ser aprovado de novo. Continuar?')) {
      return;
    }

    this.run<string>('save', () => {
      const current = this.current();
      return current
        ? this.api.updatePost(current.id, this.input()).pipe(map(() => current.id))
        : this.api.createPost(this.input()).pipe(map(r => r.id));
    }, id => {
      this.reload(id, thenApprove ? () => this.approve() : undefined);
      if (!thenApprove) {
        this.toast.success('Post salvo.');
      }
    });
  }

  protected approve(): void {
    if (this.dirty() || this.isNew()) {
      this.save(true);
      return;
    }

    this.run('approve', () => this.api.approve(this.current()!.id), () => {
      const onlyWhatsApp = this.selectedChannels().every(c => c === 'WhatsApp');
      this.toast.success(onlyWhatsApp ? 'Aprovado. No dia, ele aparece em "Para enviar hoje" com o botão do WhatsApp.'
        : 'Aprovado. Será publicado no horário marcado.');
      this.reload(this.current()!.id);
    });
  }

  protected unapprove(): void {
    this.run('unapprove', () => this.api.unapprove(this.current()!.id), () => this.reload(this.current()!.id));
  }

  protected retry(): void {
    this.run('retry', () => this.api.retry(this.current()!.id), () => {
      this.toast.success('Nova tentativa em até 1 minuto.');
      this.reload(this.current()!.id);
    });
  }

  /** Envio de teste pelo WhatsApp: zera o registro e volta a rascunho para editar e enviar de novo. */
  protected reopen(): void {
    if (!confirm('Reabrir este post? O registro do envio pelo WhatsApp será zerado e o post volta para rascunho, para você editar, aprovar e enviar de novo.')) {
      return;
    }

    const id = this.current()!.id;
    this.run('reopen', () => this.api.reopen(id), () => {
      this.toast.success('Post reaberto: edite, aprove e envie de novo.');
      this.reload(id);
    });
  }

  /** Copia o post (texto e foto) num rascunho novo e passa a editar a cópia. */
  protected duplicate(): void {
    this.run('duplicate', () => this.api.duplicate(this.current()!.id), r => {
      this.toast.success('Cópia criada como rascunho. Ajuste a data e aprove.');
      this.reload(r.id);
    });
  }

  protected discard(): void {
    if (!confirm('Descartar este post? Ele não será publicado.')) {
      return;
    }

    this.run('discard', () => this.api.discard(this.current()!.id), () => {
      this.changed.emit();
      this.closed.emit();
    });
  }

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  /**
   * Texto da IA e foto precisam de um post salvo e editável: o post novo é salvo como rascunho antes, e o já enviado
   * vira uma cópia em rascunho (o enviado não muda).
   */
  private withDraft(then: () => void): void {
    if (this.isNew()) {
      this.run('save', () => this.api.createPost(this.input()), r => this.reload(r.id, then));
    } else if (this.editable()) {
      then();
    } else if (confirm('Este post já saiu. Criar uma cópia em rascunho para mudar o texto ou a foto? O que já foi enviado não muda.')) {
      this.run('duplicate', () => this.api.duplicate(this.current()!.id), r => {
        this.toast.success('Cópia criada como rascunho. Confira a data antes de aprovar.');
        this.reload(r.id, then);
      });
    }
  }

  /** Abre o painel à vista (o botão também existe no fim do formulário) com o cursor no campo. */
  protected openRewrite(): void {
    if (this.showRewrite()) {
      this.showRewrite.set(false);
      return;
    }

    this.withDraft(() => {
      this.showPhotos.set(false);
      this.showRewrite.set(true);
      this.reveal('.rewrite', 'input');
    });
  }

  private reveal(selector: string, focus?: string): void {
    setTimeout(() => {
      const panel = this.host.nativeElement.querySelector<HTMLElement>(selector);
      panel?.scrollIntoView({ behavior: 'smooth', block: focus ? 'center' : 'start' });
      if (focus) {
        panel?.querySelector<HTMLElement>(focus)?.focus({ preventScroll: true });
      }
    });
  }

  protected rewrite(): void {
    if (this.status() === 'Approved'
      && !confirm('Um texto novo tira a aprovação: o post volta para rascunho e precisa ser aprovado de novo. Continuar?')) {
      return;
    }

    this.run('rewrite', () => this.api.rewrite(this.current()!.id, this.instruction().trim() || null), () => {
      this.showRewrite.set(false);
      this.instruction.set('');
      this.toast.success('Texto novo escrito pela IA. Revise antes de aprovar.');
      this.reload(this.current()!.id);
    });
  }

  protected togglePhotos(): void {
    if (this.showPhotos()) {
      this.showPhotos.set(false);
      return;
    }

    this.withDraft(() => {
      this.showRewrite.set(false);
      this.showPhotos.set(true);
      this.reveal('.photo');
    });
  }

  protected choosePhoto(photo: StockPhotoDto): void {
    if (!this.confirmArtChange()) {
      return;
    }

    const id = this.current()!.id;
    this.run('photo', () => this.api.setPhoto(id, photo.ref), () => {
      this.showPhotos.set(false);
      this.refreshPhoto(id);
    });
  }

  protected removePhoto(): void {
    if (!this.confirmArtChange()) {
      return;
    }

    const id = this.current()!.id;
    this.run('photo', () => this.api.removePhoto(id), () => this.refreshPhoto(id));
  }

  private confirmArtChange(): boolean {
    return this.status() !== 'Approved'
      || confirm('Trocar a foto tira a aprovação: o post volta para rascunho e precisa ser aprovado de novo. Continuar?');
  }

  /** A foto é salva na hora; os textos que estão sendo editados continuam na tela. */
  private refreshPhoto(id: string): void {
    this.api.getPost(id).subscribe({
      next: p => {
        this.current.set(p);
        this.changed.emit();
        this.artRequests.next();
      },
      error: err => this.toast.error(err),
    });
  }

  protected readonly shareable = computed(() => {
    const p = this.current();
    return !!p && canShareOnWhatsApp(p) && !this.dirty();
  });

  /** Arte + legenda pelo WhatsApp do corretor; registra o envio quando o post tem o canal WhatsApp. */
  protected sendWhatsApp(): void {
    const p = this.current();
    if (!p) return;
    this.busy.set('whatsapp');
    this.api.art(p.id, 'Feed').subscribe({
      next: async blob => {
        const result = await shareOnWhatsApp({ image: blob, fileName: 'post.png', text: p.whatsAppText ?? whatsAppPostText(p.caption, p.hashtags) });
        this.busy.set(null);
        if (result === 'cancelled') return;
        if (result === 'fallback') this.toast.success('Arte baixada e texto copiado. Anexe a imagem e cole o texto no WhatsApp.');
        if (p.targets.some(t => t.channel === 'WhatsApp' && t.status !== 'Published')) {
          this.api.markWhatsAppSent(p.id).subscribe({ next: () => this.reload(p.id), error: err => this.toast.error(err) });
        }
      },
      error: err => { this.busy.set(null); this.toast.error(err, 'Não foi possível preparar a arte.'); },
    });
  }

  private reload(id: string, then?: () => void): void {
    this.api.getPost(id).subscribe({
      next: p => {
        this.apply(p);
        this.changed.emit();
        then?.();
      },
      error: err => this.toast.error(err),
    });
  }

  private run<T>(name: string, call: () => Observable<T>, done: (result: T) => void): void {
    this.busy.set(name);
    this.error.set(null);
    call().subscribe({
      next: result => {
        this.busy.set(null);
        done(result);
      },
      error: err => {
        this.busy.set(null);
        this.error.set(problemMessage(err));
      },
    });
  }
}
