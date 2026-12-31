import { DatePipe, formatDate, NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, LOCALE_ID, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import {
  AuthService, BirthdayDto, SOCIAL_CHANNEL_LABELS, SOCIAL_STATUS_LABELS, SocialAccountsDto, SocialApi, SocialChannel, SocialPostDto,
  SocialPostStatus, WhatsAppAgendaDto, isEditablePost, problemMessage, whatsAppPending,
} from '@vitta/core';
import { Icon } from '../../shared/icon';
import { Sheet } from '../../shared/sheet';
import { ToastService } from '../../shared/toast.service';
import { shareOnWhatsApp, whatsAppPostText } from '../../shared/whatsapp';
import { mediaQuery, MOBILE_QUERY } from '../../shared/media';
import { BirthdaySheet } from './birthday-sheet';
import { CalendarLink } from './calendar-link';
import { PostEditor, toLocalInput } from './post-editor';
import { PostQueue } from './post-queue';
import { SpecialDate, specialDates } from './special-dates';
import { WhatsAppHelp } from './whatsapp-help';

interface Day {
  date: Date;
  key: string;
  inMonth: boolean;
  isToday: boolean;
  posts: SocialPostDto[];
  birthdays: BirthdayDto[];
  specials: SpecialDate[];
}

function dayKey(d: Date): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

/** Calendário dos posts das redes sociais: gerar com IA, revisar, aprovar e acompanhar a publicação. */
@Component({
  selector: 'vt-social-page',
  imports: [Icon, Sheet, RouterLink, DatePipe, NgTemplateOutlet, PostEditor, PostQueue, BirthdaySheet, WhatsAppHelp, CalendarLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './social-page.html',
  styleUrl: './social-page.scss',
})
export class SocialPage implements OnInit {
  private readonly api = inject(SocialApi);
  private readonly locale = inject(LOCALE_ID);
  private readonly auth = inject(AuthService);
  /** Modulo do plano (a API tambem recusa sem ele). */
  protected readonly aiEnabled = this.auth.hasModule('SocialAi');
  protected readonly aiTurnedOff = this.auth.aiTurnedOff;
  private readonly toast = inject(ToastService);

  protected readonly statusLabels = SOCIAL_STATUS_LABELS;
  protected readonly channelLabels = SOCIAL_CHANNEL_LABELS;
  protected readonly weekLabels = ['Seg', 'Ter', 'Qua', 'Qui', 'Sex', 'Sáb', 'Dom'];
  protected readonly legend: SocialPostStatus[] = ['Draft', 'Approved', 'Published', 'Failed'];

  protected readonly month = signal(new Date(new Date().getFullYear(), new Date().getMonth(), 1));
  protected readonly view = signal<'calendar' | 'list'>(window.matchMedia?.('(max-width: 720px)').matches ? 'list' : 'calendar');
  protected readonly posts = signal<SocialPostDto[]>([]);
  protected readonly loading = signal(true);
  protected readonly accounts = signal<SocialAccountsDto | null>(null);
  protected readonly defaultChannels = signal<SocialChannel[]>(['Instagram', 'Facebook', 'GoogleBusiness']);
  protected readonly showDiscarded = signal(false);
  protected readonly helpOpen = signal(false);

  protected readonly editing = signal<{ post: SocialPostDto | null; date: string | null; headline?: string; topic?: string; caption?: string } | null>(null);
  /** Data especial sendo escrita pela IA (chave do dia). */
  protected readonly writingSpecial = signal<string | null>(null);

  /** WhatsApp do corretor (#25): aniversariantes do período, datas especiais e o que mandar hoje. */
  protected readonly agenda = signal<WhatsAppAgendaDto | null>(null);
  protected readonly birthday = signal<BirthdayDto | null>(null);
  protected readonly sendingPost = signal<string | null>(null);
  /** Post sendo enviado aos clientes, um a um (#33). */
  protected readonly queue = signal<SocialPostDto | null>(null);
  protected readonly todayKey = signal(dayKey(new Date()));
  protected readonly todayBirthdays = computed(() =>
    (this.agenda()?.birthdays ?? []).filter(b => b.date === this.todayKey()));
  protected readonly postsToSend = computed(() => this.posts().filter(p => whatsAppPending(p)));
  protected readonly toSendCount = computed(() =>
    this.postsToSend().length + this.todayBirthdays().filter(b => b.acceptsMessages && !b.sentAt).length);

  protected readonly generateOpen = signal(false);
  protected readonly generateDays = signal(14);
  protected readonly generating = signal(false);

  protected readonly isAdmin = this.auth.isAdmin;

  protected readonly visible = computed(() =>
    this.posts().filter(p => this.showDiscarded() || (p.status !== 'Discarded' && p.status !== 'Expired')));
  protected readonly drafts = computed(() => this.posts().filter(p => p.status === 'Draft').length);
  protected readonly failures = computed(() => this.posts().filter(p => p.status === 'Failed' || p.status === 'PartiallyPublished').length);
  protected readonly connected = computed(() => this.accounts()?.accounts.filter(a => a.status === 'Active').length ?? 0);
  protected readonly needsReconnect = computed(() => this.accounts()?.accounts.some(a => a.status === 'NeedsReconnect') ?? false);

  protected readonly days = computed<Day[]>(() => {
    const first = this.month();
    const start = new Date(first);
    start.setDate(1 - ((first.getDay() + 6) % 7)); // segunda-feira da primeira semana
    const today = dayKey(new Date());
    const byDay = new Map<string, SocialPostDto[]>();
    for (const p of this.visible()) {
      const key = dayKey(new Date(p.scheduledFor));
      byDay.set(key, [...(byDay.get(key) ?? []), p]);
    }
    const birthdays = new Map<string, BirthdayDto[]>();
    for (const b of this.agenda()?.birthdays ?? []) {
      birthdays.set(b.date, [...(birthdays.get(b.date) ?? []), b]);
    }
    const specials = new Map<string, SpecialDate[]>();
    for (const s of [...specialDates(first.getFullYear() - 1), ...specialDates(first.getFullYear()), ...specialDates(first.getFullYear() + 1)]) {
      specials.set(s.key, [...(specials.get(s.key) ?? []), s]);
    }

    const days: Day[] = [];
    for (let i = 0; i < 42; i++) {
      const d = new Date(start);
      d.setDate(start.getDate() + i);
      const key = dayKey(d);
      days.push({ date: d, key, inMonth: d.getMonth() === first.getMonth(), isToday: key === today, posts: byDay.get(key) ?? [],
        birthdays: birthdays.get(key) ?? [], specials: specials.get(key) ?? [] });
    }

    // Esconde a ultima semana se ela for toda do mes seguinte.
    return days.slice(35).every(d => !d.inMonth) ? days.slice(0, 35) : days;
  });

  /** Celular: o mês cabe na tela, com marcas; os itens do dia tocado aparecem embaixo. */
  protected readonly isMobile = mediaQuery(MOBILE_QUERY);
  protected readonly selectedKey = signal(dayKey(new Date()));
  protected readonly selectedDay = computed(() => {
    const days = this.days();
    return days.find(d => d.key === this.selectedKey()) ?? days.find(d => d.inMonth)!;
  });

  protected dayLabel(d: Day): string {
    const count = (n: number, one: string, many: string) => (n ? [`${n} ${n === 1 ? one : many}`] : []);
    return [formatDate(d.date, "d 'de' MMMM", this.locale), ...count(d.posts.length, 'post', 'posts'),
      ...count(d.birthdays.length, 'aniversário', 'aniversários'), ...d.specials.map(s => s.label)].join(', ');
  }

  protected readonly listDays = computed(() =>
    this.days().filter(d => (d.posts.length > 0 || d.birthdays.length > 0 || d.specials.length > 0) && d.inMonth));

  ngOnInit(): void {
    this.load();
    this.api.getAccounts().subscribe({ next: a => this.accounts.set(a) });
    this.api.getSettings().subscribe({ next: s => this.defaultChannels.set(s.defaultChannels) });
  }

  protected load(): void {
    const first = this.month();
    const from = new Date(first.getFullYear(), first.getMonth(), 1 - 7);
    const to = new Date(first.getFullYear(), first.getMonth() + 1, 1 + 14);
    this.loading.set(true);
    this.loadAgenda();
    this.api.getPosts(from.toISOString(), to.toISOString()).subscribe({
      next: list => {
        this.posts.set(list);
        this.loading.set(false);
      },
      error: err => {
        this.loading.set(false);
        this.toast.error(err, 'Não foi possível carregar os posts.');
      },
    });
  }

  /** Aniversariantes das 6 semanas do calendário (e de hoje, para o "Para enviar hoje"). */
  protected loadAgenda(): void {
    const days = this.days();
    const today = dayKey(new Date());
    const from = [days[0].key, today].sort()[0];
    const to = [days[days.length - 1].key, today].sort()[1];
    this.todayKey.set(today);
    this.api.whatsAppAgenda(from, to).subscribe({ next: a => this.agenda.set(a), error: () => undefined });
  }

  protected openBirthday(b: BirthdayDto): void {
    this.birthday.set(b);
  }

  /**
   * Data especial: abre o post que já existe; senão a IA escreve o post do dia (com arte e foto).
   * Sem IA no plano (ou se a IA não criar nada), abre um post com título e legenda prontos para ajustar.
   */
  protected newSpecial(day: Day, s: SpecialDate): void {
    const same = this.posts().filter(p => p.status !== 'Discarded' && p.topicLabel.toLowerCase() === s.label.toLowerCase()
      && dayKey(new Date(p.scheduledFor)) === day.key);
    const existing = same.find(p => isEditablePost(p.status)) ?? same[0]; // uma cópia em rascunho vem antes da já enviada
    if (existing) {
      this.open(existing);
      return;
    }
    // Data que já passou: a geração começa de hoje e criaria um post de outro assunto.
    if (!this.aiEnabled || day.key < dayKey(new Date())) {
      this.newSpecialManual(day, s);
      return;
    }
    this.writingSpecial.set(day.key);
    this.toast.success(`Escrevendo o post de ${s.label} com a IA…`);
    this.api.generate(day.key, 1).subscribe({
      next: ids => {
        this.writingSpecial.set(null);
        this.load();
        if (!ids.length) {
          this.newSpecialManual(day, s);
          return;
        }
        this.api.getPost(ids[0]).subscribe({ next: p => this.open(p), error: () => undefined });
      },
      error: err => {
        this.writingSpecial.set(null);
        this.toast.error(problemMessage(err));
        this.newSpecialManual(day, s);
      },
    });
  }

  private newSpecialManual(day: Day, s: SpecialDate): void {
    const d = new Date(day.date);
    d.setHours(9, 0, 0, 0);
    this.editing.set({ post: null, date: toLocalInput(d.toISOString()), headline: s.headline, topic: s.label,
      caption: s.caption.replaceAll('{corretora}', this.agenda()?.brokerName || 'nossa corretora') });
  }

  /** Envia direto da lista "Para enviar hoje". */
  protected sendPost(p: SocialPostDto): void {
    this.sendingPost.set(p.id);
    this.api.art(p.id, 'Feed').subscribe({
      next: async blob => {
        const result = await shareOnWhatsApp({ image: blob, fileName: 'post.png', text: p.whatsAppText ?? whatsAppPostText(p.caption, p.hashtags) });
        this.sendingPost.set(null);
        if (result === 'cancelled') return;
        if (result === 'fallback') this.toast.success('Arte baixada e texto copiado. Anexe a imagem e cole o texto no WhatsApp.');
        this.api.markWhatsAppSent(p.id).subscribe({ next: () => this.load(), error: err => this.toast.error(err) });
      },
      error: err => { this.sendingPost.set(null); this.toast.error(err, 'Não foi possível preparar a arte.'); },
    });
  }

  protected moveMonth(delta: number): void {
    const m = this.month();
    this.month.set(new Date(m.getFullYear(), m.getMonth() + delta, 1));
    this.load();
  }

  protected goToday(): void {
    const now = new Date();
    this.month.set(new Date(now.getFullYear(), now.getMonth(), 1));
    this.load();
  }

  protected open(post: SocialPostDto): void {
    this.editing.set({ post, date: null });
  }

  protected newPost(day?: Day): void {
    let date: string | null = null;
    if (day) {
      const d = new Date(day.date);
      d.setHours(10, 0, 0, 0);
      date = toLocalInput(d.toISOString());
    }

    this.editing.set({ post: null, date });
  }

  protected generate(): void {
    this.generating.set(true);
    this.api.generate(null, this.generateDays()).subscribe({
      next: ids => {
        this.generating.set(false);
        this.generateOpen.set(false);
        this.toast.success(ids.length
          ? `${ids.length} rascunho(s) criado(s). Revise e aprove cada um.`
          : 'Nenhum dia livre no período (confira os dias da semana e a frequência em Configurações).');
        this.load();
      },
      error: err => {
        this.generating.set(false);
        this.toast.error(problemMessage(err));
      },
    });
  }

  /** Tipado para o modelo do dia (ng-template não conhece o tipo do post). */
  protected statusLabel(status: SocialPostStatus): string {
    return this.statusLabels[status];
  }

  protected hasWhatsApp(post: SocialPostDto): boolean {
    return post.targets.some(t => t.channel === 'WhatsApp');
  }

  protected channelInitials(post: SocialPostDto): string {
    return post.targets.map(t => (t.channel === 'GoogleBusiness' ? 'G' : t.channel === 'Instagram' ? 'IG' : t.channel === 'WhatsApp' ? 'WhatsApp' : 'FB')).join(' · ');
  }
}
