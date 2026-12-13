import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import {
  AuthService, SOCIAL_CHANNEL_LABELS, SOCIAL_STATUS_LABELS, SocialAccountsDto, SocialApi, SocialChannel, SocialPostDto,
  SocialPostStatus, problemMessage,
} from '@vitta/core';
import { Icon } from '../../shared/icon';
import { Sheet } from '../../shared/sheet';
import { ToastService } from '../../shared/toast.service';
import { PostEditor, toLocalInput } from './post-editor';

interface Day {
  date: Date;
  key: string;
  inMonth: boolean;
  isToday: boolean;
  posts: SocialPostDto[];
}

function dayKey(d: Date): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

/** Calendário dos posts das redes sociais: gerar com IA, revisar, aprovar e acompanhar a publicação. */
@Component({
  selector: 'vt-social-page',
  imports: [Icon, Sheet, RouterLink, DatePipe, PostEditor],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './social-page.html',
  styleUrl: './social-page.scss',
})
export class SocialPage implements OnInit {
  private readonly api = inject(SocialApi);
  private readonly auth = inject(AuthService);
  /** Modulo do plano (a API tambem recusa sem ele). */
  protected readonly aiEnabled = this.auth.hasModule('SocialAi');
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

  protected readonly editing = signal<{ post: SocialPostDto | null; date: string | null } | null>(null);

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

    const days: Day[] = [];
    for (let i = 0; i < 42; i++) {
      const d = new Date(start);
      d.setDate(start.getDate() + i);
      const key = dayKey(d);
      days.push({ date: d, key, inMonth: d.getMonth() === first.getMonth(), isToday: key === today, posts: byDay.get(key) ?? [] });
    }

    // Esconde a ultima semana se ela for toda do mes seguinte.
    return days.slice(35).every(d => !d.inMonth) ? days.slice(0, 35) : days;
  });

  protected readonly listDays = computed(() => this.days().filter(d => d.posts.length > 0 && d.inMonth));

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

  protected channelInitials(post: SocialPostDto): string {
    return post.targets.map(t => (t.channel === 'GoogleBusiness' ? 'G' : t.channel === 'Instagram' ? 'IG' : 'FB')).join(' · ');
  }
}
