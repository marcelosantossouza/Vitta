import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { filter, map, startWith } from 'rxjs';
import { AccountApi, AnnouncementDto, AuthService, BillingApi, LegalStatusDto, BillingDto, PasskeyService, PlanApi, TenantPlanDto, PlatformSharedApi, SUPER_ADMIN_HOME, TenantModule, USER_ROLE_LABELS } from '@vitta/core';
import { Icon, IconName } from '../shared/icon';
import { BrandStore } from '../shared/brand-store';
import { BrandWelcome } from './brand-welcome';
import { PasskeySheet } from '../shared/passkey-sheet';
import { LegalConsent } from './legal-consent';
import { InstallApp, InstallHelp } from '../shared/install-app';
import { Logo } from '../shared/logo';

interface NavItem {
  path: string;
  label: string;
  icon: IconName;
  /** So aparece para administradores (a API tambem exige o perfil). */
  adminOnly?: boolean;
  /** Ativo so na rota exata (o Painel da Vitta nao fica aceso nas subpaginas). */
  exact?: boolean;
  /** Recurso do plano: sem ele, o item mostra um cadeado e leva ao "Meu plano". */
  module?: TenantModule;
}

interface NavGroup {
  /** Titulo do grupo; nulo = sem titulo (Painel, no topo). */
  title: string | null;
  items: NavItem[];
}

@Component({
  selector: 'vt-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Icon, Logo, BrandWelcome, LegalConsent, InstallHelp, PasskeySheet],
  host: { '[style.--vt-brand]': 'brandColor()' },
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
})
export class Shell {
  private readonly auth = inject(AuthService);
  protected readonly homeUrl = this.auth.homeUrl;

  protected readonly menuOpen = signal(false);
  protected readonly user = this.auth.currentUser;
  protected readonly initials = computed(() =>
    (this.user()?.name ?? '?')
      .split(' ')
      .filter(Boolean)
      .slice(0, 2)
      .map(part => part[0]!.toUpperCase())
      .join(''),
  );

  /** Menu por assunto: o dia a dia em cima, cadastros de apoio embaixo; Configuracoes fica no rodape. */
  private readonly allGroups: NavGroup[] = [
    {
      title: null,
      items: [
        { path: '/painel', label: 'Painel', icon: 'dashboard' },
        { path: '/dashboard', label: 'Dashboard', icon: 'trending-up' },
      ],
    },
    {
      title: 'Carteira',
      items: [
        { path: '/clientes', label: 'Clientes', icon: 'users' },
        { path: '/apolices', label: 'Apólices', icon: 'policy' },
        { path: '/carteira', label: 'Importações', icon: 'upload' },
        { path: '/analises', label: 'Análises com IA', icon: 'sparkles', adminOnly: true },
      ],
    },
    {
      title: 'Vendas',
      items: [
        { path: '/prospeccao', label: 'Prospecção', icon: 'target', module: 'Growth' },
        { path: '/indicacoes', label: 'Indicações', icon: 'link', adminOnly: true, module: 'Growth' },
        { path: '/redes', label: 'Redes e WhatsApp', icon: 'megaphone' },
      ],
    },
    {
      title: 'Cadastros',
      items: [
        { path: '/modelos', label: 'Modelos de planilha', icon: 'sheet' },
        { path: '/seguradoras', label: 'Seguradoras', icon: 'building' },
      ],
    },
  ];
  /** Rodape: so para administradores (a API tambem exige o perfil). */
  protected readonly adminItems: NavItem[] = [
    { path: '/meu-plano', label: 'Meu plano', icon: 'money' },
    { path: '/usuarios', label: 'Usuários', icon: 'shield' },
    { path: '/configuracoes', label: 'Configurações', icon: 'settings' },
  ];
  /** Area da Vitta: a equipe nao tem corretora; cuida das corretoras, do catalogo e dos servicos da plataforma. */
  private readonly platformGroups: NavGroup[] = [
    {
      title: null,
      items: [{ path: '/vitta', label: 'Painel', icon: 'dashboard', exact: true }],
    },
    {
      title: 'Clientes da Vitta',
      items: [
        { path: '/vitta/corretoras', label: 'Corretoras', icon: 'building' },
        { path: '/vitta/propostas', label: 'Propostas', icon: 'clipboard' },
        { path: '/vitta/financeiro', label: 'Financeiro', icon: 'trending-up' },
        { path: '/vitta/planos', label: 'Planos e preços', icon: 'money' },
        { path: '/vitta/comunicados', label: 'Comunicados', icon: 'megaphone' },
      ],
    },
    {
      title: 'Catálogo',
      items: [
        { path: '/vitta/seguradoras', label: 'Seguradoras', icon: 'shield' },
        { path: '/vitta/modelos', label: 'Modelos de planilha', icon: 'sheet' },
      ],
    },
    {
      title: 'Plataforma',
      items: [
        { path: '/vitta/ia', label: 'IA e consumo', icon: 'sparkles' },
        { path: '/vitta/email', label: 'E-mail', icon: 'mail' },
        { path: '/vitta/redes', label: 'Redes sociais', icon: 'instagram' },
        { path: '/vitta/saude', label: 'Saúde', icon: 'heart' },
      ],
    },
  ];
  /** Rodape da area da Vitta. */
  protected readonly platformFooter: NavItem[] = [
    { path: '/vitta/equipe', label: 'Equipe Vitta', icon: 'users' },
    { path: '/vitta/auditoria', label: 'Auditoria', icon: 'clipboard' },
  ];
  protected readonly isSuperAdmin = this.auth.isSuperAdmin;
  protected readonly isSupport = this.auth.isSupport;
  private readonly shared = inject(PlatformSharedApi);
  private readonly router = inject(Router);
  private readonly url = toSignal(this.router.events.pipe(filter(e => e instanceof NavigationEnd), map(() => this.router.url), startWith(this.router.url)),
    { initialValue: '' });
  protected readonly onPlanPage = computed(() => this.url().startsWith('/meu-plano'));
  /** Aviso do plano para administradores: teste acabando ou vencido, ou acima do limite (sem bloquear). */
  private readonly plan = signal<TenantPlanDto | null>(null);
  protected readonly planNotice = computed<{ icon: IconName; title: string; text: string } | null>(() => {
    const p = this.plan();
    if (!p || this.auth.isSupport() || this.onPlanPage()) return null;
    if (p.inTrial && p.trialDaysLeft !== null && p.trialDaysLeft <= 3)
      return { icon: 'clock', title: `Seu teste grátis termina em ${p.trialDaysLeft} dia(s)`, text: `Depois vale o plano ${p.name}. Fale com a Vitta para continuar sem interrupção.` };
    if (p.trialExpired) return { icon: 'alert', title: 'Seu teste grátis terminou', text: `Agora valem os recursos do plano ${p.name}.` };
    if (p.warning)
      return { icon: 'trending-up', title: `Sua carteira passou do limite do plano ${p.name}`, text: `Há ${p.overLimitMonths} meses acima do limite. Sugestão: plano ${p.suggestedName}. Nada foi bloqueado.` };
    return null;
  });

  /** Aviso da cobranca (#19) para todos da corretora: atraso, so leitura ou assinatura cancelada. */
  private readonly billing = signal<BillingDto | null>(null);
  protected readonly billingNotice = computed<{ icon: IconName; title: string; text: string; danger: boolean; action?: string } | null>(() => {
    const s = this.billing()?.subscription;
    if (this.legal()?.canceledAt && !this.auth.isSupport() && !this.onPlanPage())
      return { icon: 'info', danger: true, action: 'Exportar dados', title: 'Conta cancelada: sistema só leitura',
        text: 'Seus dados continuam guardados e dá para consultar e exportar tudo. Para voltar a usar, fale com a Vitta.' };
    if (!s || this.auth.isSupport() || this.onPlanPage()) return null;
    const who = this.auth.isAdmin() ? 'Regularize em Meu plano.' : 'Avise o administrador da corretora.';
    if (s.state === 'Warning')
      return { icon: 'alert', danger: false, title: `Pagamento em atraso há ${s.daysOverdue} dia(s)`,
        text: `Em ${s.readOnlyInDays ?? 0} dia(s) o sistema fica só leitura (nada é apagado). ${who}` };
    if (s.state === 'ReadOnly')
      return { icon: 'alert', danger: true, title: 'Sistema só leitura por falta de pagamento', text: `Seus dados estão guardados e dá para consultar tudo. ${who}` };
    if (s.state === 'Canceled')
      return { icon: 'info', danger: true, title: 'Assinatura cancelada: sistema só leitura', text: `Seus dados estão guardados. ${who}` };
    return null;
  });

  /** Termos (LGPD, #20): o administrador aceita a versao vigente em nome da corretora. */
  private readonly accountApi = inject(AccountApi);
  protected readonly legal = signal<LegalStatusDto | null>(null);
  protected readonly legalLater = signal(false);
  protected readonly askLegal = computed(() =>
    this.auth.isAdmin() && !this.auth.isSupport() && !!this.legal()?.needsAcceptance && !this.legalLater());

  protected legalAccepted(): void {
    this.legal.update(l => (l ? { ...l, needsAcceptance: false } : l));
  }

  protected locked(item: NavItem): boolean {
    return !!item.module && !this.auth.hasModule(item.module);
  }

  /** Marca da corretora (cor e logo no topo do menu). */
  protected readonly brandStore = inject(BrandStore);
  private readonly planApi = inject(PlanApi);
  private readonly billingApi = inject(BillingApi);
  protected readonly brandColor = computed(() => this.brandStore.brand()?.color ?? null);
  /** Primeiro acesso do administrador: pergunta cor e logo (nao no modo suporte). */
  protected readonly askBrand = computed(() =>
    this.auth.isAdmin() && !this.auth.isSupport() && this.brandStore.brand()?.chosen === false && !this.brandAsked());
  protected readonly brandAsked = signal(false);
  /** Comunicados da Vitta no topo (cada um some ao ser fechado, lembrando no navegador). */
  protected readonly announcements = signal<AnnouncementDto[]>([]);
  protected readonly isAdmin = this.auth.isAdmin;
  protected readonly groups = computed(() =>
    this.auth.isSuperAdmin()
      ? this.platformGroups
      : this.allGroups.map(g => ({ ...g, items: g.items.filter(i => !i.adminOnly || this.isAdmin()) })),
  );
  /** Corretora do usuario, no topo do menu (nula para a equipe da Vitta). */
  protected readonly tenantName = computed(() => this.user()?.tenantName ?? null);
  protected readonly roleLabel = computed(() => {
    const role = this.auth.role();
    return role ? USER_ROLE_LABELS[role] : '';
  });

  /** Instalar como app (celular ou navegador que ofereca). */
  protected readonly app = inject(InstallApp);
  protected readonly installHelp = signal(false);
  /** Entrar com rosto ou digital (#39). */
  protected readonly passkeys = inject(PasskeyService);
  protected readonly passkeySheet = signal(false);

  protected openPasskeys(): void {
    this.closeMenu();
    this.passkeySheet.set(true);
  }

  protected async install(): Promise<void> {
    this.closeMenu();
    if (!(await this.app.install())) this.installHelp.set(true);
  }

  constructor() {
    this.app.enable();
    // Voltar do celular troca a pagina: o menu nao pode continuar por cima.
    effect(() => {
      this.url();
      this.menuOpen.set(false);
    });
    // O perfil pode ter mudado desde o login (outro admin editou): busca o atual.
    this.auth.refreshUser();
    if (!this.auth.isSuperAdmin()) {
      this.brandStore.load();
      if (this.auth.isAdmin()) this.planApi.mine().subscribe({ next: d => this.plan.set(d.status), error: () => undefined });
      this.billingApi.mine().subscribe({ next: d => this.billing.set(d), error: () => undefined });
      this.accountApi.legalStatus().subscribe({ next: d => this.legal.set(d), error: () => undefined });
      this.shared.announcements().subscribe({
        next: list => this.announcements.set(list.filter(a => !this.dismissed().includes(a.id))),
        error: () => undefined,
      });
    }
  }

  private dismissed(): string[] {
    try {
      return JSON.parse(localStorage.getItem('vitta.announcements.closed') ?? '[]') as string[];
    } catch {
      return [];
    }
  }

  protected dismiss(id: string): void {
    this.announcements.update(list => list.filter(a => a.id !== id));
    try {
      localStorage.setItem('vitta.announcements.closed', JSON.stringify([...this.dismissed(), id].slice(-50)));
    } catch {
      /* ignore */
    }
  }

  /** Sai do suporte: registra na auditoria e volta para a area da Vitta. */
  protected exitSupport(): void {
    const back = () => {
      this.brandStore.clear();
      this.auth.endSupport();
      void this.router.navigateByUrl(SUPER_ADMIN_HOME);
    };
    this.shared.exitSupport().subscribe({ next: back, error: back });
  }

  protected toggleMenu(): void {
    this.menuOpen.update(open => !open);
  }

  protected closeMenu(): void {
    this.menuOpen.set(false);
  }

  protected logout(): void {
    this.auth.logout();
  }
}
