import { ChangeDetectionStrategy, Component, inject, signal } from "@angular/core";
import {
  ANALYSIS_FREQUENCY_LABELS, AnalysisFrequency, formatBrl, PlanCatalog, PlanDefinition, PlanTier, PlatformApi, problemMessage, TENANT_MODULE_LABELS,
  TenantModule,
} from '@vitta/core';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast.service';

/** Planos e regras comerciais (#18): limites, preços, módulos, teste grátis, anual e fundador. */
@Component({
  selector: 'vt-vitta-plans',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page">
      <div class="page-header"><div><h1>Planos e preços</h1>
        <p class="subtitle">O porte da corretora sai das apólices ativas e dos usuários. Passar do limite só gera aviso e sugestão; nada é bloqueado.</p></div></div>

      @if (catalog(); as c) {
        <div class="plans">
          @for (p of c.plans; track p.tier; let i = $index) {
            <section class="card block plan">
              <div class="plan__head">
                <input class="plan__name" [value]="p.name" (input)="setPlan(i, { name: $any($event.target).value })" maxlength="40" aria-label="Nome do plano" />
                <span class="badge">{{ tierLabel[p.tier] }}</span>
              </div>
              <label class="field">Frase curta
                <input [value]="p.tagline ?? ''" (input)="setPlan(i, { tagline: $any($event.target).value })" maxlength="80" /></label>
              <div class="two">
                <label class="field">Mensalidade (R$)
                  <input type="number" min="0" step="1" [value]="p.monthlyPrice" (input)="setPlan(i, { monthlyPrice: +$any($event.target).value })" /></label>
                <label class="field">Implantação (R$)
                  <input type="number" min="0" step="1" [value]="p.setupFee" (input)="setPlan(i, { setupFee: +$any($event.target).value })" /></label>
                <label class="field">Apólices ativas até
                  <input type="number" min="1" [value]="p.maxPolicies ?? ''" [placeholder]="i === 2 ? 'sem limite' : ''"
                    (input)="setPlan(i, { maxPolicies: $any($event.target).value === '' ? null : +$any($event.target).value })" /></label>
                <label class="field">Usuários incluídos
                  <input type="number" min="1" [value]="p.includedUsers" (input)="setPlan(i, { includedUsers: +$any($event.target).value })" /></label>
                <label class="field">Usuário extra (R$/mês)
                  <input type="number" min="0" step="1" [value]="p.extraUserPrice" (input)="setPlan(i, { extraUserPrice: +$any($event.target).value })" /></label>
                <label class="field">Análise com IA
                  <select [value]="p.analysisFrequency" (change)="setPlan(i, { analysisFrequency: $any($event.target).value })">
                    @for (f of frequencies; track f) { <option [value]="f" [selected]="f === p.analysisFrequency">{{ freqLabel[f] }}</option> }
                  </select></label>
              </div>
              <div class="field">Módulos
                @for (m of modules; track m) {
                  <label class="check"><input type="checkbox" [checked]="p.modules.includes(m)" (change)="toggleModule(i, m)" /> {{ moduleLabel[m] }}</label>
                }
              </div>
              <p class="muted small">Anual: {{ money(p.monthlyPrice * c.annualMonthsCharged) }} por ano ({{ c.annualMonthsCharged }} meses).</p>
            </section>
          }
        </div>

        <section class="card block rules">
          <h2><vt-icon name="settings" [size]="18" /> Regras</h2>
          <div class="rules__grid">
            <label class="field">Teste grátis (dias)
              <input type="number" min="0" max="90" [value]="c.trialDays" (input)="setRule({ trialDays: +$any($event.target).value })" />
              <span class="hint">Tudo liberado durante o teste.</span></label>
            <label class="field">Plano anual: meses pagos
              <input type="number" min="1" max="12" [value]="c.annualMonthsCharged" (input)="setRule({ annualMonthsCharged: +$any($event.target).value })" />
              <span class="hint">Paga estes meses e usa 12.</span></label>
            <label class="field">Aviso de limite depois de (meses seguidos)
              <input type="number" min="1" max="12" [value]="c.overLimitMonths" (input)="setRule({ overLimitMonths: +$any($event.target).value })" /></label>
            <label class="field">Fundador: plano
              <select [value]="c.founderTier" (change)="setRule({ founderTier: $any($event.target).value })">
                @for (p of c.plans; track p.tier) { <option [value]="p.tier" [selected]="p.tier === c.founderTier">{{ p.name }}</option> }
              </select></label>
            <label class="field">Fundador: preço (R$/mês)
              <input type="number" min="0" [value]="c.founderPrice" (input)="setRule({ founderPrice: +$any($event.target).value })" /></label>
            <label class="field">Fundador: garantido por (meses)
              <input type="number" min="0" max="60" [value]="c.founderMonths" (input)="setRule({ founderMonths: +$any($event.target).value })" /></label>
          </div>
          @if (error(); as e) { <div class="alert alert--danger"><vt-icon name="alert" [size]="18" /><span>{{ e }}</span></div> }
          <div class="form-actions">
            <button class="btn btn--ghost" type="button" (click)="load()" [disabled]="saving()">Desfazer</button>
            <button class="btn btn--primary" type="button" (click)="save()" [disabled]="saving()">{{ saving() ? 'Salvando…' : 'Salvar planos' }}</button>
          </div>
          <p class="muted small">Mudar preços vale para propostas e corretoras novas; quem tem preço de fundador mantém o preço garantido.</p>
        </section>
      } @else { <div class="card skeleton" style="height: 18rem"></div> }
    </div>
  `,
  styleUrl: './vitta-styles.scss',
  styles: `
    .plans { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 1rem; }
    .plan__head { display: flex; align-items: center; gap: 0.5rem; justify-content: space-between; }
    .plan__name { font-size: 1.15rem; font-weight: 700; border: 1px solid transparent; background: transparent; padding: 0.2rem 0.4rem; margin-left: -0.4rem;
      border-radius: 8px; min-width: 0; flex: 1; &:hover, &:focus { border-color: var(--vt-border); background: var(--vt-surface); } }
    .two { display: grid; grid-template-columns: 1fr 1fr; gap: 0.6rem 0.75rem; }
    .rules { margin-top: 1rem; }
    .rules__grid { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 0.75rem; }
    @media (max-width: 1100px) { .plans { grid-template-columns: 1fr; } }
    @media (max-width: 720px) { .rules__grid { grid-template-columns: 1fr; } }
  `,
})
export class VittaPlans {
  private readonly api = inject(PlatformApi);
  private readonly toast = inject(ToastService);

  protected readonly catalog = signal<PlanCatalog | null>(null);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly modules: TenantModule[] = ['PortfolioAi', 'SpreadsheetAi', 'Growth', 'SocialAi'];
  protected readonly moduleLabel = TENANT_MODULE_LABELS;
  protected readonly frequencies: AnalysisFrequency[] = ['Monthly', 'Weekly'];
  protected readonly freqLabel = ANALYSIS_FREQUENCY_LABELS;
  protected readonly tierLabel: Record<PlanTier, string> = { Small: 'Pequena', Medium: 'Média', Large: 'Grande' };
  protected readonly money = formatBrl;

  constructor() {
    this.load();
  }

  protected load(): void {
    this.error.set(null);
    this.api.plans().subscribe({ next: d => this.catalog.set(structuredClone(d.catalog)), error: err => this.toast.error(err, 'Não foi possível carregar os planos.') });
  }

  protected setPlan(index: number, change: Partial<PlanDefinition>): void {
    this.catalog.update(c => c && { ...c, plans: c.plans.map((p, i) => (i === index ? { ...p, ...change } : p)) });
  }

  protected toggleModule(index: number, module: TenantModule): void {
    const p = this.catalog()!.plans[index];
    this.setPlan(index, { modules: p.modules.includes(module) ? p.modules.filter(m => m !== module) : [...p.modules, module] });
  }

  protected setRule(change: Partial<PlanCatalog>): void {
    this.catalog.update(c => c && { ...c, ...change });
  }

  protected save(): void {
    const c = this.catalog();
    if (!c) return;
    this.saving.set(true);
    this.error.set(null);
    this.api.savePlans(c).subscribe({
      next: () => { this.saving.set(false); this.toast.success('Planos salvos.'); this.load(); },
      error: err => { this.saving.set(false); this.error.set(problemMessage(err, 'Não foi possível salvar.')); },
    });
  }
}
