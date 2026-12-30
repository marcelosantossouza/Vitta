import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import {
  BILLING_MODE_LABELS, BILLING_STATE_LABELS, BillingApi, BillingSettings, FinanceDto, formatBrl, INVOICE_STATUS_LABELS, problemMessage,
} from '@vitta/core';
import { ColumnChart, ColumnSeries, SERIES_COLORS } from '../../shared/charts';
import { EmptyState } from '../../shared/empty-state';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast.service';
import { whatsApp } from './vitta-shared';

const MONTHS = ['jan', 'fev', 'mar', 'abr', 'mai', 'jun', 'jul', 'ago', 'set', 'out', 'nov', 'dez'];

/** Financeiro (#19): receita recorrente, recebido, inadimplentes, cancelamentos, regras da cobrança e nota fiscal. */
@Component({
  selector: 'vt-vitta-finance',
  imports: [Icon, RouterLink, ColumnChart, EmptyState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page">
      <div class="page-header"><div><h1>Financeiro</h1>
        <p class="subtitle">Assinaturas das corretoras: quanto entra, quem está em atraso e as regras da cobrança.</p></div></div>

      @if (data(); as d) {
        <div class="card gateway" [class.warn]="d.mode !== 'Production'">
          <vt-icon [name]="d.mode === 'Production' ? 'shield' : 'info'" [size]="18" />
          <div>
            <strong>Cobrança: {{ modeLabel[d.mode] }}</strong>
            <span class="muted small">
              @switch (d.mode) {
                @case ('Disabled') { Nenhuma corretora é cobrada. Coloque ASAAS_API_KEY, ASAAS_WEBHOOK_TOKEN e ASAAS_ENVIRONMENT no .env do servidor (docs/cobranca.md). }
                @case ('Simulated') { Nada sai do servidor: use “Simular pago” no detalhe da corretora para testar. }
                @case ('Sandbox') { Conta de testes do Asaas: nenhuma cobrança é real. }
                @default { Cobranças reais. }
              }
              @if (d.mode === 'Sandbox' || d.mode === 'Production') {
                Webhook: {{ d.webhookConfigured ? 'token configurado' : 'SEM token (ASAAS_WEBHOOK_TOKEN)' }}@if (d.webhookUrl) { · URL <code>{{ d.webhookUrl }}</code> }
              }
            </span>
          </div>
        </div>

        <div class="kpis">
          <div class="card kpi kpi--highlight"><span class="kpi__icon"><vt-icon name="trending-up" /></span>
            <div><span class="kpi__label">Receita recorrente (mês)</span><strong class="kpi__value">{{ money(d.mrr) }}</strong>
              <span class="kpi__hint">{{ d.activeSubscriptions }} assinatura(s) ativa(s)</span></div></div>
          <div class="card kpi"><span class="kpi__icon"><vt-icon name="check" /></span>
            <div><span class="kpi__label">Recebido neste mês</span><strong class="kpi__value">{{ money(d.receivedThisMonth) }}</strong></div></div>
          <div class="card kpi"><span class="kpi__icon"><vt-icon name="clock" /></span>
            <div><span class="kpi__label">Em aberto</span><strong class="kpi__value">{{ money(d.openAmount) }}</strong><span class="kpi__hint">a vencer</span></div></div>
          <div class="card kpi"><span class="kpi__icon warn"><vt-icon name="alert" /></span>
            <div><span class="kpi__label">Em atraso</span><strong class="kpi__value">{{ money(d.overdueAmount) }}</strong>
              <span class="kpi__hint">{{ d.delinquent.length }} corretora(s)</span></div></div>
        </div>

        <div class="cols">
          <section class="card block">
            <div class="row-head"><h2><vt-icon name="money" [size]="18" /> Recebido por mês</h2>
              <button class="btn btn--sm btn--ghost" type="button" (click)="showTable.set(!showTable())">{{ showTable() ? 'Ver gráfico' : 'Ver tabela' }}</button></div>
            @if (showTable()) {
              <table class="responsive"><thead><tr><th>Mês</th><th class="num">Recebido</th></tr></thead>
                <tbody>@for (m of d.months; track m.month) { <tr><td data-label="Mês">{{ monthLabel(m.month) }}</td><td data-label="Recebido" class="num">{{ money(m.received) }}</td></tr> }</tbody></table>
            } @else {
              <vt-column-chart [labels]="labels()" [series]="series()" [format]="money" [axisFormat]="axis" label="Recebido por mês, últimos 6 meses" [height]="220" />
            }
          </section>

          <section class="card block">
            <h2><vt-icon name="alert" [size]="18" /> Inadimplentes</h2>
            @if (d.delinquent.length === 0) {
              <vt-empty-state icon="check" title="Ninguém em atraso" text="Quando uma fatura vence sem pagamento, a corretora aparece aqui." />
            } @else {
              <ul class="people">
                @for (t of d.delinquent; track t.tenantId) {
                  <li>
                    <div><a [routerLink]="['/vitta/corretoras', t.tenantId]"><strong>{{ t.tenantName }}</strong></a>
                      <span class="muted small">{{ t.daysOverdue }} dia(s) de atraso · {{ money(t.overdueAmount) }}</span></div>
                    <span [class]="'badge ' + (t.state === 'ReadOnly' ? 'badge--danger' : 'badge--warning')">{{ stateLabel[t.state] }}</span>
                    @if (wa(t.adminPhone, t.tenantName); as link) { <a class="btn btn--sm btn--ghost" [href]="link" target="_blank" rel="noopener" title="WhatsApp"><vt-icon name="whatsapp" [size]="14" /></a> }
                  </li>
                }
              </ul>
              <p class="muted small">Só leitura depois de {{ d.settings.readOnlyAfterDays }} dias de atraso. Nada é apagado.</p>
            }
          </section>
        </div>

        <section class="card card--flush">
          <div class="card__header"><h2><vt-icon name="building" [size]="18" /> Assinaturas</h2></div>
          @if (d.subscriptions.length === 0) {
            <div class="pad"><vt-empty-state icon="building" title="Nenhuma assinatura ainda" text="Ative no detalhe da corretora ou a própria corretora ativa em Meu plano." /></div>
          } @else {
            <div class="table-wrap"><table class="responsive">
              <thead><tr><th>Corretora</th><th>Situação</th><th class="num">Valor</th><th>Próximo vencimento</th></tr></thead>
              <tbody>
                @for (t of d.subscriptions; track t.tenantId) {
                  <tr>
                    <td data-label="Corretora"><a class="primary-cell" [routerLink]="['/vitta/corretoras', t.tenantId]">{{ t.tenantName }}</a></td>
                    <td data-label="Situação"><span [class]="'badge ' + badge(t.state)">{{ stateLabel[t.state] }}</span></td>
                    <td data-label="Valor" class="num">{{ money(t.amount) }}{{ t.cycle === 'Annual' ? '/ano' : '/mês' }}</td>
                    <td data-label="Próximo vencimento">{{ t.nextDueDate ? date(t.nextDueDate) : '—' }}</td>
                  </tr>
                }
              </tbody>
            </table></div>
          }
        </section>

        <div class="cols">
          <section class="card block">
            <h2><vt-icon name="clipboard" [size]="18" /> Últimas faturas</h2>
            @if (d.recentInvoices.length === 0) { <p class="muted">Nenhuma fatura ainda.</p> }
            <ul class="people">
              @for (i of d.recentInvoices; track i.id) {
                <li><div><strong>{{ i.tenantName }}</strong><span class="muted small">{{ i.description }} · vence {{ date(i.dueDate) }}</span></div>
                  <span class="amount">{{ money(i.amount) }}</span>
                  <span [class]="'badge ' + invoiceBadge(i.status)">{{ invoiceLabel[i.status] }}</span></li>
              }
            </ul>
          </section>
          <section class="card block">
            <h2><vt-icon name="trending-down" [size]="18" /> Cancelamentos (90 dias)</h2>
            @if (d.canceled.length === 0) { <p class="muted">Nenhum cancelamento.</p> }
            <ul class="people">
              @for (t of d.canceled; track t.tenantId) {
                <li><div><a [routerLink]="['/vitta/corretoras', t.tenantId]"><strong>{{ t.tenantName }}</strong></a>
                  <span class="muted small">{{ t.canceledAt ? date(t.canceledAt) : '' }}@if (t.cancelReason) { · {{ t.cancelReason }} }</span></div></li>
              }
            </ul>
          </section>
        </div>

        <section class="card block">
          <h2><vt-icon name="settings" [size]="18" /> Regras da cobrança e nota fiscal</h2>
          @if (form(); as f) {
            <div class="grid">
              <label class="field">Dias de atraso até ficar só leitura
                <input type="number" min="1" max="90" [value]="f.readOnlyAfterDays" (input)="set({ readOnlyAfterDays: +$any($event.target).value })" />
                <span class="hint">Antes disso a corretora só vê o aviso. Nenhum dado é apagado.</span></label>
            </div>
            <label class="check"><input type="checkbox" [checked]="f.serviceInvoiceEnabled" (change)="set({ serviceInvoiceEnabled: $any($event.target).checked })" />
              Emitir nota fiscal de serviço pelo Asaas quando o pagamento entrar (precisa de CNPJ e da prefeitura configurada no Asaas)</label>
            <div class="grid">
              <label class="field span">Descrição do serviço
                <input [value]="f.serviceDescription ?? ''" (input)="set({ serviceDescription: $any($event.target).value })" maxlength="500" /></label>
              <label class="field">Código do serviço municipal
                <input [value]="f.municipalServiceCode ?? ''" (input)="set({ municipalServiceCode: $any($event.target).value })" placeholder="Ex.: 01.07" maxlength="30" /></label>
              <label class="field">ISS (%)
                <input type="number" min="0" max="10" step="0.01" [value]="f.issRate" (input)="set({ issRate: +$any($event.target).value })" /></label>
              <label class="field span">Observações na nota
                <input [value]="f.serviceInvoiceNotes ?? ''" (input)="set({ serviceInvoiceNotes: $any($event.target).value })" maxlength="500" /></label>
            </div>
            @if (formError(); as e) { <div class="alert alert--danger"><vt-icon name="alert" [size]="18" /><span>{{ e }}</span></div> }
            <div class="form-actions"><button class="btn btn--primary" type="button" (click)="save()" [disabled]="saving()">{{ saving() ? 'Salvando…' : 'Salvar regras' }}</button></div>
          }
        </section>
      } @else {
        <div class="card skeleton" style="height: 16rem"></div>
      }
    </div>
  `,
  styleUrl: './vitta-styles.scss',
  styles: `
    .page { display: grid; gap: 1rem; }
    .gateway { display: flex; gap: 0.7rem; align-items: flex-start; > div { display: grid; gap: 0.15rem; } code { font-size: max(0.8rem, var(--vt-fmin)); overflow-wrap: anywhere; } }
    .gateway.warn { background: var(--vt-warning-soft); border-color: transparent; }
    .kpi__icon.warn { background: var(--vt-danger-soft); color: var(--vt-danger); }
    .cols { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); gap: 1rem; align-items: start; }
    .row-head { display: flex; justify-content: space-between; align-items: center; gap: 0.5rem; h2 { margin: 0; } }
    .people { list-style: none; margin: 0; padding: 0; display: grid;
      li { display: flex; align-items: center; gap: 0.6rem; padding: 0.55rem 0; border-bottom: 1px solid var(--vt-border); }
      li:last-child { border-bottom: 0; }
      li > div { display: grid; flex: 1; min-width: 0; } }
    .amount { font-weight: 650; font-variant-numeric: tabular-nums; white-space: nowrap; }
    .grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(14rem, 1fr)); gap: 0.7rem; .span { grid-column: 1 / -1; } }
    .pad { padding: 1rem; }
    @media (max-width: 900px) { .cols { grid-template-columns: 1fr; } }
  `,
})
export class VittaFinance {
  private readonly api = inject(BillingApi);
  private readonly toast = inject(ToastService);

  protected readonly data = signal<FinanceDto | null>(null);
  protected readonly form = signal<BillingSettings | null>(null);
  protected readonly saving = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly showTable = signal(false);
  protected readonly money = formatBrl;
  protected readonly axis = (v: number) => (v >= 1000 ? `R$ ${Math.round(v / 100) / 10} mil` : `R$ ${Math.round(v)}`);
  protected readonly modeLabel = BILLING_MODE_LABELS;
  protected readonly stateLabel = BILLING_STATE_LABELS;
  protected readonly invoiceLabel = INVOICE_STATUS_LABELS;
  protected readonly labels = computed(() => (this.data()?.months ?? []).map(m => this.monthLabel(m.month)));
  protected readonly series = computed<ColumnSeries[]>(() => [
    { key: 'received', label: 'Recebido', color: SERIES_COLORS[0], values: (this.data()?.months ?? []).map(m => m.received) },
  ]);

  constructor() {
    this.load();
  }

  private load(): void {
    this.api.finance().subscribe({
      next: d => { this.data.set(d); this.form.set({ ...d.settings }); },
      error: err => this.toast.error(err, 'Não foi possível carregar o financeiro.'),
    });
  }

  protected set(change: Partial<BillingSettings>): void {
    this.form.update(f => (f ? { ...f, ...change } : f));
  }

  protected save(): void {
    const f = this.form();
    if (!f) return;
    this.saving.set(true);
    this.formError.set(null);
    this.api.saveSettings(f).subscribe({
      next: () => { this.saving.set(false); this.toast.success('Regras salvas.'); this.load(); },
      error: err => { this.saving.set(false); this.formError.set(problemMessage(err, 'Não foi possível salvar.')); },
    });
  }

  protected monthLabel(iso: string): string {
    const [y, m] = iso.split('-').map(Number);
    return `${MONTHS[m - 1]}/${String(y).slice(2)}`;
  }

  protected date(iso: string): string {
    return new Date(iso.length === 10 ? iso + 'T12:00:00' : iso).toLocaleDateString('pt-BR');
  }

  protected wa(phone: string | null, name: string): string | null {
    return whatsApp(phone, `Olá! Aqui é da equipe Vitta. Vimos uma fatura em aberto da ${name}. Podemos ajudar?`);
  }

  protected badge(state: string): string {
    return ({ Ok: 'badge--success', Warning: 'badge--warning', ReadOnly: 'badge--danger' } as Record<string, string>)[state] ?? '';
  }

  protected invoiceBadge(status: string): string {
    return ({ Pending: 'badge--info', Paid: 'badge--success', Overdue: 'badge--danger' } as Record<string, string>)[status] ?? '';
  }
}
