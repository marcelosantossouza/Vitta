import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AnnouncementDto, AuthService, PlatformSharedApi, SUPER_ADMIN_HOME, USER_ROLE_LABELS } from '@vitta/core';
import { Icon, IconName } from '../shared/icon';
import { BrandStore } from '../shared/brand-store';
import { BrandWelcome } from './brand-welcome';
import { Logo } from '../shared/logo';

interface NavItem {
  path: string;
  label: string;
  icon: IconName;
  /** So aparece para administradores (a API tambem exige o perfil). */
  adminOnly?: boolean;
  /** Ativo so na rota exata (o Painel da Vitta nao fica aceso nas subpaginas). */
  exact?: boolean;
}

interface NavGroup {
  /** Titulo do grupo; nulo = sem titulo (Painel, no topo). */
  title: string | null;
  items: NavItem[];
}

@Component({
  selector: 'vt-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Icon, Logo, BrandWelcome],
  host: { '[style.--vt-brand]': 'brandColor()' },
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
})
export class Shell {
  private readonly auth = inject(AuthService);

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
        { path: '/prospeccao', label: 'Prospecção', icon: 'target' },
        { path: '/indicacoes', label: 'Indicações', icon: 'link', adminOnly: true },
        { path: '/redes', label: 'Redes sociais', icon: 'megaphone' },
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
  /** Marca da corretora (cor e logo no topo do menu). */
  protected readonly brandStore = inject(BrandStore);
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

  constructor() {
    // O perfil pode ter mudado desde o login (outro admin editou): busca o atual.
    this.auth.refreshUser();
    if (!this.auth.isSuperAdmin()) {
      this.brandStore.load();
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
