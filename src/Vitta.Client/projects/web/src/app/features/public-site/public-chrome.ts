import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Logo } from '../../shared/logo';

/** Topo das páginas públicas da Vitta (preços, cadastro, termos). */
@Component({
  selector: 'vt-public-header',
  imports: [RouterLink, Logo],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="top">
      <a routerLink="/" aria-label="Vitta, início"><vt-logo [size]="36" /></a>
      <nav>
        <a routerLink="/precos">Preços</a>
        <a routerLink="/entrar">Entrar</a>
        <a class="btn btn--primary btn--sm" routerLink="/cadastro">Testar grátis</a>
      </nav>
    </header>
  `,
  styles: `
    .top { display: flex; align-items: center; justify-content: space-between; gap: 1rem; padding: 1rem 1.25rem; max-width: 1120px; margin: 0 auto; }
    nav { display: flex; align-items: center; gap: 1rem; a:not(.btn) { display: inline-flex; align-items: center; min-height: 40px; color: var(--vt-text); text-decoration: none; font-weight: 600; font-size: max(0.92rem, var(--vt-fmin)); } }
    @media (max-width: 480px) { nav { gap: 0.7rem; } nav a:not(.btn):first-child { display: none; } }
  `,
})
export class PublicHeader {}

@Component({
  selector: 'vt-public-footer',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <footer class="foot">
      <span>© {{ year }} Vitta · vitta.corretoras&#64;gmail.com</span>
      <nav><a routerLink="/termos">Termos de uso</a><a routerLink="/privacidade">Privacidade</a><a routerLink="/tratamento-de-dados">Tratamento de dados (LGPD)</a></nav>
    </footer>
  `,
  styles: `
    .foot { max-width: 1120px; margin: 2rem auto 0; padding: 1.25rem; border-top: 1px solid var(--vt-border); display: flex; justify-content: space-between;
      gap: 0.8rem; flex-wrap: wrap; color: var(--vt-muted); font-size: max(0.85rem, var(--vt-fmin)); }
    nav { display: flex; gap: 1rem; flex-wrap: wrap; a { color: inherit; } }
  `,
})
export class PublicFooter {
  protected readonly year = new Date().getFullYear();
}
