import { computed, inject, Injectable, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, tap } from 'rxjs';
import { AuthApi } from '../api/auth-api';
import { AUTH_ROUTES } from '../config/api-config';
import { SignupInput } from '../models/account';
import { ChangePasswordRequest, LoginRequest, LoginResponse, UserDto, UserRole } from '../models/auth';
import { TenantModule } from '../models/platform';

export const AUTH_STORAGE_KEY = 'vitta.auth';
/** Sessao da equipe da Vitta guardada enquanto ela esta dentro de uma corretora (suporte). */
export const SUPPORT_RETURN_KEY = 'vitta.auth.return';

/** Página inicial da equipe da Vitta (superadmin). */
export const SUPER_ADMIN_HOME = '/vitta';

interface StoredSession {
  accessToken: string;
  expiresAt: string;
  user: UserDto;
}

function readSession(key = AUTH_STORAGE_KEY): StoredSession | null {
  try {
    const raw = localStorage.getItem(key);
    if (!raw) return null;
    const session = JSON.parse(raw) as StoredSession;
    if (!session?.accessToken || !session.expiresAt || isExpired(session.expiresAt)) {
      localStorage.removeItem(key);
      return null;
    }
    return session;
  } catch {
    return null;
  }
}

function isExpired(expiresAt: string): boolean {
  const time = Date.parse(expiresAt);
  return Number.isNaN(time) || time <= Date.now();
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly api = inject(AuthApi);
  private readonly router = inject(Router);
  private readonly routes = inject(AUTH_ROUTES);
  private readonly session = signal<StoredSession | null>(readSession());

  readonly currentUser = computed(() => this.session()?.user ?? null);
  readonly isAuthenticated = computed(() => {
    const s = this.session();
    return !!s && !isExpired(s.expiresAt);
  });

  /** Perfil do usuario logado. Quem decide de verdade e a API; aqui so serve para esconder o que nao se aplica. */
  readonly role = computed<UserRole | null>(() => this.currentUser()?.role ?? null);
  readonly isAdmin = computed(() => this.role() === 'Admin');
  /** Equipe da Vitta: só cadastra corretoras e seguradoras (não tem corretora, não vê dados de ninguém). */
  readonly isSuperAdmin = computed(() => this.role() === 'SuperAdmin');
  /** Pagina inicial depois de entrar: a equipe da Vitta vai para as corretoras. */
  readonly homeUrl = computed(() => (this.isSuperAdmin() ? SUPER_ADMIN_HOME : this.routes.home));
  /** Assistentes nao excluem registros. */
  readonly canDelete = computed(() => this.role() === 'Admin' || this.role() === 'Broker');
  readonly mustChangePassword = computed(() => !!this.currentUser()?.mustChangePassword);
  /** Equipe da Vitta dentro de uma corretora (modo suporte, sessao curta e auditada). */
  readonly isSupport = computed(() => !!this.currentUser()?.support);

  /** A corretora desligou a IA em Configurações. */
  readonly aiTurnedOff = computed(() => !!this.currentUser()?.aiTurnedOff);

  /** Modulo de IA no plano da corretora (a API e quem decide; aqui so troca o botao por "fale com a Vitta"). */
  hasModule(module: TenantModule): boolean {
    if (module !== 'Growth' && this.aiTurnedOff()) return false;
    const modules = this.currentUser()?.modules;
    return modules == null || modules.includes(module);
  }

  /** Token valido atual, ou null se ausente/expirado. */
  get token(): string | null {
    const s = this.session();
    if (!s) return null;
    if (isExpired(s.expiresAt)) {
      this.clear();
      return null;
    }
    return s.accessToken;
  }

  /** Cadastro da corretora pelo site (#20): cria com teste grátis e já entra. */
  signup(input: SignupInput): Observable<LoginResponse> {
    return this.api.signup(input).pipe(tap(response => this.store(response)));
  }

  login(request: LoginRequest): Observable<LoginResponse> {
    return this.api.login(request).pipe(tap(response => this.store(response)));
  }

  /** Sessão obtida com rosto ou digital (PasskeyService). */
  enter(response: LoginResponse): void {
    this.store(response);
  }

  /** Atualiza nome/perfil a partir da API (perfil pode ter mudado desde o login). */
  refreshUser(): void {
    if (!this.isAuthenticated()) return;
    this.api.me().subscribe({ next: user => this.updateUser(user), error: () => undefined });
  }

  changePassword(request: ChangePasswordRequest): Observable<void> {
    return this.api.changePassword(request).pipe(
      tap(() => {
        const user = this.currentUser();
        if (user) this.updateUser({ ...user, mustChangePassword: false });
      }),
    );
  }

  private updateUser(user: UserDto): void {
    const s = this.session();
    if (!s) return;
    this.persist({ ...s, user });
  }

  /** Entra na corretora como suporte: guarda a sessao da equipe da Vitta para voltar depois. */
  startSupport(response: LoginResponse): void {
    const current = this.session();
    if (current && !current.user.support) {
      try {
        localStorage.setItem(SUPPORT_RETURN_KEY, JSON.stringify(current));
      } catch {
        /* ignore */
      }
    }
    this.store(response);
  }

  /** Sai do suporte e volta para a sessao da equipe da Vitta (ou para o login, se ela expirou). */
  endSupport(): boolean {
    const back = readSession(SUPPORT_RETURN_KEY);
    try {
      localStorage.removeItem(SUPPORT_RETURN_KEY);
    } catch {
      /* ignore */
    }
    if (back) {
      this.persist(back);
      return true;
    }
    this.clear();
    return false;
  }

  /** Limpa a sessao e volta para a tela de entrada. */
  logout(redirect = true): void {
    if (this.isSupport()) {
      // Sair durante o suporte volta para a area da Vitta.
      if (this.endSupport()) {
        void this.router.navigateByUrl(SUPER_ADMIN_HOME);
        return;
      }
    }
    this.clear();
    if (redirect) {
      void this.router.navigate([this.routes.login]);
    }
  }

  private store(response: LoginResponse): void {
    this.persist({ accessToken: response.accessToken, expiresAt: response.expiresAt, user: response.user });
  }

  private persist(session: StoredSession): void {
    this.session.set(session);
    try {
      localStorage.setItem(AUTH_STORAGE_KEY, JSON.stringify(session));
    } catch {
      /* storage indisponivel (modo privado): sessao fica so em memoria */
    }
  }

  private clear(): void {
    this.session.set(null);
    try {
      localStorage.removeItem(AUTH_STORAGE_KEY);
    } catch {
      /* ignore */
    }
  }
}
