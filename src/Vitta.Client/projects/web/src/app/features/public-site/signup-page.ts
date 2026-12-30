import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { AccountApi, AuthService, problemMessage, PublicPlansDto } from '@vitta/core';
import { Icon } from '../../shared/icon';
import { PublicFooter, PublicHeader } from './public-chrome';

/** Cadastro da corretora pelo site (#20): cria com teste grátis, registra o aceite dos termos e já entra. */
@Component({
  selector: 'vt-signup-page',
  imports: [Icon, RouterLink, PublicHeader, PublicFooter],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <vt-public-header />
    <main class="wrap">
      <section class="pitch">
        <p class="eyebrow">Teste grátis por {{ trialDays() }} dias</p>
        <h1>Crie a conta da sua corretora em 1 minuto.</h1>
        <ul>
          <li><vt-icon name="check" [size]="18" /> Tudo liberado durante o teste, sem cartão.</li>
          <li><vt-icon name="check" [size]="18" /> Importe a planilha de cada seguradora e veja a carteira mês a mês.</li>
          <li><vt-icon name="check" [size]="18" /> Perdas x adiamentos, comissão e análise com IA.</li>
          <li><vt-icon name="check" [size]="18" /> Os dados são seus: exporte quando quiser.</li>
        </ul>
        <p class="muted small">Já tem conta? <a routerLink="/entrar">Entrar</a></p>
      </section>

      <form class="card form" (submit)="$event.preventDefault(); submit()" novalidate>
        <h2>Dados da corretora</h2>
        <label class="field">Nome da corretora
          <input name="broker" autocomplete="organization" maxlength="120" [value]="broker()" (input)="broker.set($any($event.target).value)" /></label>
        <div class="two">
          <label class="field">Seu nome
            <input name="name" autocomplete="name" maxlength="150" [value]="name()" (input)="name.set($any($event.target).value)" /></label>
          <label class="field">Celular (WhatsApp)
            <input name="phone" type="tel" autocomplete="tel" placeholder="(21) 99999-0000" [value]="phone()" (input)="phone.set($any($event.target).value)" /></label>
        </div>
        <label class="field">E-mail (será o seu login)
          <input name="email" type="email" autocomplete="email" maxlength="200" [value]="email()" (input)="email.set($any($event.target).value)" /></label>
        <label class="field">Senha
          <input name="password" type="password" autocomplete="new-password" [value]="password()" (input)="password.set($any($event.target).value)" />
          <span class="hint">Pelo menos 8 caracteres.</span></label>
        <div class="two">
          <label class="field">Apólices ativas (aproximado)
            <input name="policies" type="number" min="0" [value]="policies()" (input)="policies.set(+$any($event.target).value)" /></label>
          <label class="field">Quantas pessoas vão usar
            <input name="users" type="number" min="1" [value]="users()" (input)="users.set(+$any($event.target).value)" /></label>
        </div>
        <!-- Campo escondido contra robos: pessoas nao veem nem preenchem. -->
        <input class="hp" name="website" tabindex="-1" autocomplete="off" aria-hidden="true" [value]="website()" (input)="website.set($any($event.target).value)" />
        <label class="check terms">
          <input type="checkbox" [checked]="accept()" (change)="accept.set($any($event.target).checked)" />
          <span>Li e aceito os <a routerLink="/termos" target="_blank">Termos de uso</a>, a <a routerLink="/privacidade" target="_blank">Política de privacidade</a>
            e o <a routerLink="/tratamento-de-dados" target="_blank">Acordo de tratamento de dados (LGPD)</a>.</span>
        </label>
        @if (error(); as e) { <div class="alert alert--danger" role="alert"><vt-icon name="alert" [size]="18" /><span>{{ e }}</span></div> }
        <button class="btn btn--primary btn--block btn--lg" type="submit" [disabled]="busy()">{{ busy() ? 'Criando sua conta…' : 'Criar conta e começar' }}</button>
        <p class="muted small center">Sem cartão. Você escolhe o plano depois do teste.</p>
      </form>
    </main>
    <vt-public-footer />
  `,
  styles: `
    :host { display: block; min-height: 100vh; background: var(--vt-bg); }
    .wrap { max-width: 1120px; margin: 0 auto; padding: 1.5rem 1.25rem 2rem; display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 30rem); gap: 2.5rem; align-items: start; }
    .pitch { display: grid; gap: 1rem; padding-top: 1rem;
      h1 { margin: 0; font-size: clamp(1.7rem, 3.6vw, 2.5rem); letter-spacing: -0.03em; line-height: 1.1; }
      ul { list-style: none; margin: 0; padding: 0; display: grid; gap: 0.7rem; font-size: 1.02rem; }
      li { display: flex; gap: 0.55rem; align-items: flex-start; vt-icon { color: var(--vt-primary); margin-top: 2px; flex-shrink: 0; } }
      p { margin: 0; } a { color: var(--vt-primary); font-weight: 650; } }
    .eyebrow { color: var(--vt-primary); font-weight: 700; text-transform: uppercase; letter-spacing: 0.06em; font-size: max(0.8rem, var(--vt-fmin)); }
    .form { display: grid; gap: 0.8rem; h2 { margin: 0; font-size: 1.15rem; } }
    .two { display: grid; grid-template-columns: 1fr 1fr; gap: 0.8rem; }
    .hp { position: absolute; left: -9999px; width: 1px; height: 1px; opacity: 0; }
    .terms { align-items: flex-start; font-size: max(0.9rem, var(--vt-fmin)); line-height: 1.45; a { color: var(--vt-primary); } input { margin-top: 3px; } }
    .center { text-align: center; margin: 0; }
    @media (max-width: 860px) { .wrap { grid-template-columns: 1fr; gap: 1.25rem; } .pitch { padding-top: 0; } }
    @media (max-width: 480px) { .two { grid-template-columns: 1fr; } }
  `,
})
export class SignupPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly plans = signal<PublicPlansDto | null>(null);

  protected readonly broker = signal('');
  protected readonly name = signal('');
  protected readonly phone = signal('');
  protected readonly email = signal('');
  protected readonly password = signal('');
  protected readonly policies = signal(0);
  protected readonly users = signal(1);
  protected readonly website = signal('');
  protected readonly accept = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly trialDays = computed(() => this.plans()?.trialDays ?? 14);

  constructor() {
    inject(AccountApi).publicPlans().subscribe({ next: p => this.plans.set(p), error: () => undefined });
  }

  protected submit(): void {
    if (!this.broker().trim() || !this.name().trim() || !this.email().includes('@')) {
      this.error.set('Preencha o nome da corretora, o seu nome e o e-mail.');
      return;
    }
    if (this.password().length < 8) { this.error.set('A senha precisa ter pelo menos 8 caracteres.'); return; }
    if (!this.accept()) { this.error.set('Para criar a conta, aceite os termos, a política de privacidade e o acordo de tratamento de dados.'); return; }
    this.busy.set(true);
    this.error.set(null);
    this.auth.signup({
      brokerName: this.broker().trim(), adminName: this.name().trim(), email: this.email().trim(), phone: this.phone().trim() || null,
      password: this.password(), activePolicies: Math.max(0, this.policies() || 0), users: Math.max(1, this.users() || 1), acceptTerms: true,
      website: this.website() || null,
    }).subscribe({
      next: () => void this.router.navigateByUrl(this.auth.homeUrl()),
      error: err => { this.busy.set(false); this.error.set(problemMessage(err, 'Não foi possível criar a conta. Tente de novo.')); },
    });
  }
}
