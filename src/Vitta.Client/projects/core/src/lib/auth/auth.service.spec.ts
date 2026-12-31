import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { AUTH_STORAGE_KEY, AuthService } from './auth.service';

const user = { id: '1', name: 'Carlos Souza', email: 'carlos@vitta.local' };

function inFuture(minutes = 60): string {
  return new Date(Date.now() + minutes * 60_000).toISOString();
}

describe('AuthService', () => {
  beforeEach(() => {
    localStorage.clear();
  });

  function setup(): { service: AuthService; http: HttpTestingController } {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    return { service: TestBed.inject(AuthService), http: TestBed.inject(HttpTestingController) };
  }

  it('comeca deslogado sem sessao salva', () => {
    const { service } = setup();
    expect(service.isAuthenticated()).toBe(false);
    expect(service.token).toBeNull();
  });

  it('login guarda token, usuario e persiste no localStorage', () => {
    const { service, http } = setup();
    service.login({ email: user.email, password: 'x' }).subscribe();
    http.expectOne('/api/auth/login').flush({ accessToken: 'abc', expiresAt: inFuture(), user });

    expect(service.isAuthenticated()).toBe(true);
    expect(service.token).toBe('abc');
    expect(service.currentUser()?.name).toBe('Carlos Souza');
    expect(JSON.parse(localStorage.getItem(AUTH_STORAGE_KEY)!).accessToken).toBe('abc');
  });

  it('pagina inicial: painel para a corretora, area da Vitta para a equipe', () => {
    localStorage.setItem(AUTH_STORAGE_KEY, JSON.stringify({ accessToken: 'a', expiresAt: inFuture(), user: { ...user, role: 'Admin' } }));
    expect(setup().service.homeUrl()).toBe('/painel');

    TestBed.resetTestingModule();
    localStorage.setItem(AUTH_STORAGE_KEY, JSON.stringify({ accessToken: 'a', expiresAt: inFuture(), user: { ...user, role: 'SuperAdmin' } }));
    const { service } = setup();
    expect(service.isSuperAdmin()).toBe(true);
    expect(service.isAdmin()).toBe(false);
    expect(service.homeUrl()).toBe('/vitta');
  });

  it('suporte: guarda a sessao da equipe e volta para ela ao sair', () => {
    localStorage.setItem(AUTH_STORAGE_KEY, JSON.stringify({ accessToken: 'super', expiresAt: inFuture(), user: { ...user, role: 'SuperAdmin' } }));
    const { service } = setup();
    service.startSupport({ accessToken: 'sup', expiresAt: inFuture(), user: { ...user, role: 'Admin', mustChangePassword: false, support: true, tenantName: 'Corretora X' } });

    expect(service.token).toBe('sup');
    expect(service.isSupport()).toBe(true);
    expect(service.isAdmin()).toBe(true);

    expect(service.endSupport()).toBe(true);
    expect(service.token).toBe('super');
    expect(service.isSuperAdmin()).toBe(true);
  });

  it('modulos: sem lista libera; com lista, so o que esta nela', () => {
    localStorage.setItem(AUTH_STORAGE_KEY, JSON.stringify({ accessToken: 'a', expiresAt: inFuture(), user: { ...user, role: 'Admin', modules: ['PortfolioAi'] } }));
    const { service } = setup();
    expect(service.hasModule('PortfolioAi')).toBe(true);
    expect(service.hasModule('SocialAi')).toBe(false);
    expect(service.aiTurnedOff()).toBe(false);
  });

  it('IA desligada pela corretora: para os modulos de IA e mantem a prospeccao', () => {
    localStorage.setItem(AUTH_STORAGE_KEY, JSON.stringify({ accessToken: 'a', expiresAt: inFuture(),
      user: { ...user, role: 'Admin', modules: ['SocialAi', 'Growth'], aiTurnedOff: true } }));
    const { service } = setup();
    expect(service.aiTurnedOff()).toBe(true);
    expect(service.hasModule('SocialAi')).toBe(false);
    expect(service.hasModule('Growth')).toBe(true);
  });

  it('restaura sessao valida do localStorage', () => {
    localStorage.setItem(AUTH_STORAGE_KEY, JSON.stringify({ accessToken: 'saved', expiresAt: inFuture(), user }));
    const { service } = setup();
    expect(service.isAuthenticated()).toBe(true);
    expect(service.token).toBe('saved');
  });

  it('descarta sessao expirada', () => {
    localStorage.setItem(AUTH_STORAGE_KEY, JSON.stringify({ accessToken: 'old', expiresAt: inFuture(-5), user }));
    const { service } = setup();
    expect(service.isAuthenticated()).toBe(false);
    expect(service.token).toBeNull();
    expect(localStorage.getItem(AUTH_STORAGE_KEY)).toBeNull();
  });

  it('logout limpa a sessao e volta para /entrar', () => {
    localStorage.setItem(AUTH_STORAGE_KEY, JSON.stringify({ accessToken: 'saved', expiresAt: inFuture(), user }));
    const { service } = setup();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    service.logout();

    expect(service.isAuthenticated()).toBe(false);
    expect(localStorage.getItem(AUTH_STORAGE_KEY)).toBeNull();
    expect(navigate).toHaveBeenCalledWith(['/entrar']);
  });
});
