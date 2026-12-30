import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ANALYSIS_FREQUENCY_LABELS, AccountApi, formatBrl, PublicPlansDto } from '@vitta/core';
import { Icon } from '../../shared/icon';
import { PublicFooter, PublicHeader } from './public-chrome';

/** Página de preços do site da Vitta (planos lidos da configuração da área da Vitta). */
@Component({
  selector: 'vt-pricing-page',
  imports: [Icon, RouterLink, PublicHeader, PublicFooter],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <vt-public-header />
    <main class="wrap">
      <section class="intro">
        <p class="eyebrow">Planos e preços</p>
        <h1>Um plano para cada tamanho de corretora.</h1>
        <p class="lead">Comece com {{ data()?.trialDays ?? 14 }} dias grátis, com tudo liberado. Sem cartão para testar.</p>
        <div class="toggle" role="radiogroup" aria-label="Forma de cobrança">
          <button type="button" role="radio" [attr.aria-checked]="!annual()" [class.on]="!annual()" (click)="annual.set(false)">Mensal</button>
          <button type="button" role="radio" [attr.aria-checked]="annual()" [class.on]="annual()" (click)="annual.set(true)">
            Anual <span class="save">{{ 12 - (data()?.annualMonthsCharged ?? 10) }} meses grátis</span></button>
        </div>
      </section>

      @if (data(); as d) {
        <div class="plans">
          @for (p of d.plans; track p.plan.tier) {
            <article class="card plan" [class.plan--hl]="p.plan.tier === d.founderTier">
              @if (p.plan.tier === d.founderTier) { <span class="badge badge--primary">Recomendado</span> }
              <h2>{{ p.plan.name }}</h2>
              @if (p.plan.tagline) { <p class="muted">{{ p.plan.tagline }}</p> }
              @if (annual()) {
                <p class="price"><strong>{{ money(p.annualTotal) }}</strong><span>/ano</span></p>
                <p class="muted small">equivale a {{ money(p.annualTotal / 12) }}/mês</p>
              } @else {
                <p class="price"><strong>{{ money(p.plan.monthlyPrice) }}</strong><span>/mês</span></p>
                <p class="muted small">ou {{ money(p.annualTotal) }} por ano</p>
              }
              <ul>
                <li><vt-icon name="policy" [size]="16" /> {{ p.policyLimit }}</li>
                <li><vt-icon name="users" [size]="16" /> {{ p.plan.includedUsers }} usuários (extra {{ money(p.plan.extraUserPrice) }}/mês)</li>
                <li><vt-icon name="sparkles" [size]="16" /> Análise da carteira com IA {{ freq[p.plan.analysisFrequency] }}</li>
                @for (m of p.moduleLabels; track m) { @if (!m.startsWith('Análise da carteira')) { <li><vt-icon name="check" [size]="16" /> {{ m }}</li> } }
                <li><vt-icon name="clock" [size]="16" /> Implantação {{ p.plan.setupFee ? money(p.plan.setupFee) : 'grátis' }}</li>
              </ul>
              <a class="btn btn--block" [class.btn--primary]="p.plan.tier === d.founderTier" routerLink="/cadastro">Testar grátis</a>
            </article>
          }
        </div>
        <div class="card founder">
          <vt-icon name="award" [size]="22" />
          <div><strong>Corretoras fundadoras:</strong> plano {{ founderName(d) }} por {{ money(d.founderPrice) }}/mês, preço garantido por {{ d.founderMonths }} meses.
            <span class="muted">Vagas limitadas, fale com a equipe da Vitta.</span></div>
        </div>
        <section class="faq">
          <h2>Perguntas frequentes</h2>
          <details><summary>Como funciona o teste grátis?</summary><p>Você cria a conta, usa tudo por {{ d.trialDays }} dias e só depois escolhe o plano. Não pedimos cartão para testar.</p></details>
          <details><summary>E se a carteira passar do limite do plano?</summary><p>Nada é bloqueado. Se passar do limite por dois meses seguidos, avisamos e sugerimos o plano certo.</p></details>
          <details><summary>Como pago?</summary><p>Pix, boleto ou cartão, pela página segura do nosso parceiro de pagamentos. Mensal ou anual.</p></details>
          <details><summary>Posso cancelar?</summary><p>Sim, a qualquer momento, em Meu plano. Antes de sair, você exporta todos os seus dados.</p></details>
          <details><summary>Meus dados ficam seguros?</summary><p>Os dados da sua corretora são seus. Ficam separados das outras corretoras, com backup diário. Veja a <a routerLink="/privacidade">política de privacidade</a>.</p></details>
        </section>
      } @else {
        <div class="card skeleton" style="height: 20rem"></div>
      }
    </main>
    <vt-public-footer />
  `,
  styles: `
    :host { display: block; min-height: 100vh; background: var(--vt-bg); }
    .wrap { max-width: 1120px; margin: 0 auto; padding: 1rem 1.25rem 2rem; display: grid; gap: 1.5rem; }
    .intro { text-align: center; display: grid; gap: 0.6rem; justify-items: center; }
    .eyebrow { margin: 0; color: var(--vt-primary); font-weight: 700; text-transform: uppercase; letter-spacing: 0.06em; font-size: max(0.8rem, var(--vt-fmin)); }
    h1 { margin: 0; font-size: clamp(1.7rem, 4vw, 2.6rem); letter-spacing: -0.03em; }
    .lead { margin: 0; color: var(--vt-muted); font-size: 1.05rem; }
    .toggle { display: inline-flex; background: var(--vt-surface); border: 1px solid var(--vt-border); border-radius: 999px; padding: 4px; margin-top: 0.4rem;
      button { border: 0; background: none; padding: 0.5rem 1rem; min-height: 40px; border-radius: 999px; font: inherit; font-weight: 600; cursor: pointer; color: var(--vt-muted); }
      button.on { background: var(--vt-primary); color: #fff; .save { color: #d8f3eb; } }
      .save { font-size: max(0.75rem, var(--vt-fmin)); color: var(--vt-primary); margin-left: 0.25rem; } }
    .plans { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 1rem; align-items: stretch; }
    .plan { display: flex; flex-direction: column; gap: 0.6rem; > .btn { margin-top: auto; }
      h2 { margin: 0; font-size: 1.25rem; } p { margin: 0; } .badge { justify-self: start; }
      ul { list-style: none; margin: 0.3rem 0; padding: 0; display: grid; gap: 0.5rem; align-content: start; font-size: max(0.93rem, var(--vt-fmin)); }
      li { display: flex; gap: 0.5rem; align-items: flex-start; vt-icon { color: var(--vt-primary); margin-top: 2px; flex-shrink: 0; } } }
    .plan--hl { border: 2px solid var(--vt-primary); }
    .price { display: flex; align-items: baseline; gap: 0.25rem; strong { font-size: 2.2rem; letter-spacing: -0.03em; font-variant-numeric: tabular-nums; } span { color: var(--vt-muted); } }
    .founder { display: flex; gap: 0.8rem; align-items: center; background: var(--vt-primary-soft); border-color: transparent; vt-icon { color: var(--vt-primary); flex-shrink: 0; } }
    .faq { display: grid; gap: 0.5rem; max-width: 760px; width: 100%; margin: 0 auto;
      h2 { font-size: 1.3rem; margin: 0 0 0.4rem; text-align: center; }
      details { background: var(--vt-surface); border: 1px solid var(--vt-border); border-radius: var(--vt-radius-sm); padding: 0.4rem 1rem; }
      summary { padding: 0.4rem 0; font-weight: 650; cursor: pointer; } p { margin: 0.5rem 0 0; color: var(--vt-muted); } }
    @media (max-width: 900px) { .plans { grid-template-columns: 1fr; } }
  `,
})
export class PricingPage {
  protected readonly data = signal<PublicPlansDto | null>(null);
  protected readonly annual = signal(false);
  protected readonly money = formatBrl;
  protected readonly freq = ANALYSIS_FREQUENCY_LABELS;

  constructor() {
    inject(AccountApi).publicPlans().subscribe({ next: d => this.data.set(d), error: () => undefined });
  }

  protected founderName(d: PublicPlansDto): string {
    return d.plans.find(p => p.plan.tier === d.founderTier)?.plan.name ?? '';
  }
}
