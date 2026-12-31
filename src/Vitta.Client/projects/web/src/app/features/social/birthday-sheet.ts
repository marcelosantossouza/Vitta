import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, DestroyRef, inject, input, OnInit, output, signal } from '@angular/core';
import { AuthService, BirthdayDto, SocialApi, StockPhotoDto, problemMessage } from '@vitta/core';
import { Icon } from '../../shared/icon';
import { Sheet } from '../../shared/sheet';
import { ToastService } from '../../shared/toast.service';
import { shareOnWhatsApp, waLink } from '../../shared/whatsapp';
import { PhotoPicker } from './photo-picker';

/** Aniversário de um cliente (#25): cartão com a marca da corretora, mensagem pronta e envio pelo WhatsApp do corretor. */
@Component({
  selector: 'vt-birthday-sheet',
  imports: [Icon, Sheet, DatePipe, PhotoPicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <vt-sheet [title]="'Aniversário de ' + b().firstName" (closed)="closed.emit()">
      <div class="bday">
        <div class="art-col">
          <div class="card-art">@if (cardUrl(); as src) { <img [src]="src" alt="Cartão de aniversário" [class.loading]="loadingCard()" /> } @else { <div class="skeleton"></div> }</div>
          @if (photos() || canPickPhoto()) {
            <div class="photo-actions">
              @if (canPickPhoto()) {
                <button class="btn btn--sm" type="button" [disabled]="loadingCard()" (click)="picking.set(!picking())">
                  <vt-icon name="image" [size]="14" /> {{ picking() ? 'Fechar fotos' : 'Trocar foto' }}</button>
              }
              @if (photos()) {
                <button class="btn btn--sm btn--ghost" type="button" [disabled]="loadingCard()" (click)="otherPhoto()">
                  <vt-icon name="refresh" [size]="14" /> {{ loadingCard() ? 'Trocando…' : 'Outra foto' }}</button>
              }
              @if (hasPhoto()) {
                <button class="btn btn--sm btn--ghost" type="button" [disabled]="loadingCard()" (click)="setPhoto('none')">Sem foto</button>
              }
            </div>
          }
          @if (picking()) {
            <vt-photo-picker defaultQuery="bolo de aniversário" placeholder="Buscar foto (ex.: flores, balões)" [busy]="loadingCard()"
              (picked)="choosePhoto($event)" />
          }
        </div>
        <div class="info">
          <p class="who"><strong>{{ b().name }}</strong> faz {{ b().age }} anos em {{ b().date + 'T12:00' | date: "dd 'de' MMMM" }}.</p>
          @if (b().phone) { <p class="small muted">Celular: +{{ b().phone }}</p> }
          @else { <p class="small warn"><vt-icon name="alert" [size]="12" /> Sem celular no cadastro: você escolhe a conversa no WhatsApp.</p> }
          @if (sentAt(); as at) {
            <span class="badge badge--success"><vt-icon name="check" [size]="12" /> {{ byEmail() ? 'E-mail automático enviado em' : 'Enviado em' }} {{ at | date: 'dd/MM HH:mm' }}</span>
            @if (!byEmail()) {
              <button class="link-btn" type="button" (click)="undoSent()" title="Use se foi um teste: o aniversário volta a ficar pendente">Desfazer envio</button>
            }
          }
        </div>

        @if (!accepts()) {
          <div class="alert alert--warning"><vt-icon name="alert" [size]="18" />
            <span>{{ b().firstName }} pediu para não receber mensagens (LGPD). O envio fica bloqueado.</span></div>
        } @else {
          @if (aiEnabled) {
            @if (askingAi()) {
              <div class="ai">
                <strong class="ai__title"><vt-icon name="sparkles" [size]="16" /> Gerar outra mensagem com a IA</strong>
                <input [value]="instruction()" (input)="instruction.set($any($event.target).value)" maxlength="500"
                  (keydown.enter)="$event.preventDefault(); writeWithAi()"
                  placeholder="Opcional: como quer? Ex.: mais curta, mais formal" aria-label="Como quer a mensagem (opcional)" />
                <span class="hint">O Vitta não envia o nome do cliente à IA: ele entra depois. O texto abaixo será substituído.</span>
                <div class="ai__actions">
                  <button class="btn btn--ghost btn--sm" type="button" [disabled]="writing()" (click)="askingAi.set(false)">Fechar</button>
                  <button class="btn btn--primary btn--sm" type="button" [disabled]="writing()" (click)="writeWithAi()">
                    <vt-icon name="sparkles" [size]="14" /> {{ writing() ? 'Escrevendo…' : 'Gerar agora' }}</button>
                </div>
              </div>
            } @else {
              <button class="btn btn--primary ai-open" type="button" (click)="askingAi.set(true)">
                <vt-icon name="sparkles" [size]="16" /> Gerar texto com IA</button>
            }
          }
          <label class="field"><span class="msg-head">Mensagem
              @if (b().texts.length > 1) {
                <button class="link-btn" type="button" (click)="otherText()"><vt-icon name="refresh" [size]="13" /> Outra mensagem</button>
              }</span>
            <textarea rows="5" maxlength="1000" [value]="text()" (input)="text.set($any($event.target).value)"></textarea>
            <span class="hint">Cada cliente recebe uma mensagem diferente. Mude à vontade só para este envio; a corretora pode definir a própria mensagem em "Lista de clientes no WhatsApp", no topo da página.</span>
          </label>
          <div class="actions">
            <button class="btn btn--wa" type="button" [disabled]="busy()" (click)="sendWithCard()">
              <vt-icon name="whatsapp" [size]="18" /> Enviar com o cartão</button>
            @if (b().phone) {
              <a class="btn" [href]="link()" target="_blank" rel="noopener" (click)="openChat()">
                <vt-icon name="message" [size]="16" /> Abrir a conversa com {{ b().firstName }}</a>
            }
          </div>
          <p class="small muted">"Enviar com o cartão": no celular, abre o WhatsApp com a imagem e o texto e você escolhe {{ b().firstName }}.
            "Abrir a conversa": vai direto para {{ b().firstName }} só com o texto (bom no computador).</p>
        }

        <label class="check small">
          <input type="checkbox" [checked]="!accepts()" (change)="toggleOptOut($any($event.target).checked)" />
          {{ b().firstName }} não quer receber mensagens (aniversário e datas especiais)
        </label>
      </div>
    </vt-sheet>
  `,
  styles: `
    .bday { display: grid; gap: 0.9rem; }
    .art-col { display: grid; grid-template-columns: minmax(0, 1fr); gap: 0.4rem; justify-items: start; }
    @media (max-width: 720px) { .art-col .card-art { max-width: none; } vt-photo-picker { max-width: none; width: 100%; } }
    .photo-actions { display: flex; flex-wrap: wrap; gap: 0.4rem; }
    vt-photo-picker { max-width: 420px; }
    .ai-open { justify-self: start; gap: 0.4rem; }
    .ai { display: grid; gap: 0.5rem; padding: 0.875rem; border-radius: 12px; border: 1px solid var(--vt-primary);
      background: color-mix(in srgb, var(--vt-primary) 6%, transparent); }
    .ai__title { display: flex; align-items: center; gap: 0.375rem; }
    .ai__actions { display: flex; justify-content: flex-end; flex-wrap: wrap; gap: 0.5rem; }
    .msg-head { display: flex; justify-content: space-between; align-items: center; gap: 0.5rem; }
    .link-btn { display: inline-flex; align-items: center; gap: 0.25rem; border: 0; background: none; color: var(--vt-primary); font: inherit;
      font-size: max(0.8125rem, var(--vt-fmin)); font-weight: 600; cursor: pointer; padding: 0; }
    img.loading { opacity: 0.5; }
    .card-art { width: 100%; max-width: 380px; aspect-ratio: 4 / 5; border-radius: var(--vt-radius-sm); overflow: hidden; background: var(--vt-bg);
      img, .skeleton { width: 100%; height: 100%; display: block; } }
    .info p { margin: 0 0 0.2rem; }
    .warn { color: var(--vt-warning-text, #9a5b00); }
    .actions { display: flex; gap: 0.6rem; flex-wrap: wrap; }
    .btn--wa { background: #15803d; border-color: #15803d; color: #fff; gap: 0.45rem; &:hover:not(:disabled) { background: #166534; } }
  `,
})
export class BirthdaySheet implements OnInit {
  private readonly api = inject(SocialApi);
  private readonly toast = inject(ToastService);

  readonly b = input.required<BirthdayDto>();
  /** Banco de fotos ligado: mostra "Outra foto". */
  readonly photos = input(false);
  /** Banco de fotos configurado: dá para buscar e escolher a foto. */
  readonly canPickPhoto = input(false);
  readonly closed = output<void>();
  /** Enviado ou preferência mudada: o calendário recarrega. */
  readonly changed = output<void>();

  protected readonly cardUrl = signal<string | null>(null);
  protected readonly text = signal('');
  protected readonly busy = signal(false);
  protected readonly accepts = signal(true);
  protected readonly sentAt = signal<string | null>(null);
  /** Saiu sozinho por e-mail: não dá para desfazer, e o corretor ainda pode mandar pelo WhatsApp. */
  protected readonly byEmail = signal(false);
  protected readonly loadingCard = signal(false);
  protected readonly aiEnabled = inject(AuthService).hasModule('SocialAi');
  protected readonly askingAi = signal(false);
  protected readonly writing = signal(false);
  protected readonly instruction = signal('');
  protected readonly picking = signal(false);
  /** Foto do cartão: nula = automática; "none" = só a cor; senão, a escolhida. */
  private readonly photo = signal<string | null>(null);
  protected readonly hasPhoto = computed(() => (this.photo() === null ? this.photos() : this.photo() !== 'none'));
  /** Modelos da IA já mostrados aqui, para a próxima vir diferente. */
  private used: string[] = [];
  private card: Blob | null = null;
  private shuffle = 0;
  private textIndex = 0;

  constructor() {
    inject(DestroyRef).onDestroy(() => { const u = this.cardUrl(); if (u) URL.revokeObjectURL(u); });
  }

  ngOnInit(): void {
    const b = this.b();
    this.text.set(b.text);
    this.accepts.set(b.acceptsMessages);
    this.sentAt.set(b.sentAt);
    this.byEmail.set(b.sentChannel === 'Email');
    this.loadCard();
  }

  private loadCard(photo = this.photo()): void {
    this.loadingCard.set(true);
    this.api.birthdayCard(this.b().clientId, this.shuffle, photo).subscribe({
      next: blob => {
        const old = this.cardUrl();
        this.card = blob;
        this.cardUrl.set(URL.createObjectURL(blob));
        if (old) URL.revokeObjectURL(old);
        this.photo.set(photo);
        this.loadingCard.set(false);
      },
      error: () => {
        this.loadingCard.set(false);
        if (photo) this.toast.error('Não foi possível usar esta foto. Escolha outra.');
      },
    });
  }

  protected otherPhoto(): void {
    this.shuffle++;
    this.loadCard(null);
  }

  /** O cartão só muda se a foto nova carregar; se falhar, continua o anterior. */
  protected setPhoto(ref: string): void {
    this.picking.set(false);
    this.loadCard(ref);
  }

  protected choosePhoto(photo: StockPhotoDto): void {
    this.setPhoto(photo.ref);
  }

  protected writeWithAi(): void {
    if (this.writing()) return;
    this.writing.set(true);
    this.api.birthdayText(this.b().clientId, this.instruction().trim() || null, this.used).subscribe({
      next: r => {
        this.writing.set(false);
        this.used = [...this.used, r.template].slice(-5);
        this.text.set(r.text);
        this.toast.success('Mensagem nova pronta. Revise antes de enviar.');
      },
      error: err => { this.writing.set(false); this.toast.error(problemMessage(err)); },
    });
  }

  protected otherText(): void {
    const texts = this.b().texts;
    this.textIndex = (this.textIndex + 1) % texts.length;
    this.text.set(texts[this.textIndex]);
  }

  protected link(): string {
    return waLink(this.text(), this.b().phone);
  }

  protected async sendWithCard(): Promise<void> {
    if (!this.card) { this.toast.error('O cartão ainda está carregando.'); return; }
    this.busy.set(true);
    const result = await shareOnWhatsApp({ image: this.card, fileName: `aniversario-${this.b().firstName.toLowerCase()}.png`, text: this.text(), phone: this.b().phone });
    this.busy.set(false);
    if (result === 'cancelled') return;
    if (result === 'fallback') this.toast.success('Cartão baixado e mensagem copiada: anexe a imagem na conversa.');
    this.markSent();
  }

  protected openChat(): void {
    this.markSent();
  }

  protected undoSent(): void {
    if (!confirm('Desfazer o registro deste envio? Use se foi um teste: o aniversário volta a ficar pendente.')) return;
    this.api.undoBirthdaySent(this.b().clientId, Number(this.b().date.slice(0, 4))).subscribe({
      next: () => { this.sentAt.set(null); this.changed.emit(); this.toast.success('Envio desfeito.'); },
      error: err => this.toast.error(problemMessage(err)),
    });
  }

  private markSent(): void {
    if (this.sentAt() && !this.byEmail()) return;
    this.api.markBirthdaySent(this.b().clientId, Number(this.b().date.slice(0, 4))).subscribe({
      next: () => { this.sentAt.set(new Date().toISOString()); this.byEmail.set(false); this.changed.emit(); },
      error: err => this.toast.error(problemMessage(err)),
    });
  }

  protected toggleOptOut(optOut: boolean): void {
    this.api.setClientMessages(this.b().clientId, !optOut).subscribe({
      next: () => { this.accepts.set(!optOut); this.changed.emit(); },
      error: err => this.toast.error(problemMessage(err)),
    });
  }
}
