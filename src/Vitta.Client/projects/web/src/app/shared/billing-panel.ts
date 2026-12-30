import { ChangeDetectionStrategy, Component, effect, inject, input, signal, untracked } from '@angular/core';
import {
  BILLING_CYCLE_LABELS, BILLING_STATE_LABELS, BillingApi, BillingDto, formatBrl, INVOICE_STATUS_LABELS, InvoiceDto, PAYMENT_METHOD_LABELS, PaymentMethod,
  problemMessage, validTaxId,
} from '@vitta/core';
import { Observable } from 'rxjs';
import { Icon } from './icon';
import { ToastService } from './toast.service';

/**
 * Assinatura e faturas (#19). Sem `tenantId`: a própria corretora (Meu plano). Com `tenantId`: a equipe da Vitta
 * (detalhe da corretora), que também escolhe implantação/vencimento, cancela e simula pagamentos no modo simulado.
 */
@Component({
  selector: 'vt-billing-panel',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card block billing">
      <div class="head">
        <h2><vt-icon name="money" [size]="18" /> Assinatura e faturas</h2>
        @if (data(); as d) {
          @if (d.subscription; as s) { <span class="badge" [class]="'badge ' + stateBadge(s.state)">{{ stateLabel[s.state] }}</span> }
          @if (d.mode === 'Simulated' || d.mode === 'Sandbox') { <span class="badge badge--info">{{ d.mode === 'Simulated' ? 'Simulado' : 'Sandbox' }}</span> }
        }
      </div>

      @if (data(); as d) {
        @if (d.subscription; as s) {
          @if (s.state === 'Warning') {
            <div class="alert alert--warning"><vt-icon name="alert" [size]="18" />
              <span><strong>Pagamento em atraso há {{ s.daysOverdue }} dia(s).</strong> Pague a fatura vencida para evitar o modo só
                leitura{{ s.readOnlyInDays !== null ? ' (em ' + s.readOnlyInDays + ' dia(s))' : '' }}. Nenhum dado é apagado.</span></div>
          } @else if (s.state === 'ReadOnly') {
            <div class="alert alert--danger"><vt-icon name="alert" [size]="18" />
              <span><strong>O sistema está só leitura</strong> por atraso de {{ s.daysOverdue }} dias. Seus dados estão guardados; assim que o pagamento entrar, tudo volta.</span></div>
          } @else if (s.state === 'Canceled') {
            <div class="alert alert--info"><vt-icon name="info" [size]="18" />
              <span><strong>Assinatura cancelada</strong>@if (s.canceledAt) { em {{ dateTime(s.canceledAt) }} }@if (s.cancelReason) { ({{ s.cancelReason }}) }.
                O sistema fica só leitura e os dados continuam guardados.</span></div>
          }
          @if (s.state !== 'Canceled') {
            <dl class="facts">
              <div><dt>Valor</dt><dd>{{ money(s.amount) }} {{ s.cycle === 'Annual' ? '/ano' : '/mês' }}</dd></div>
              <div><dt>Forma de pagamento</dt><dd>{{ s.methodLabel }}</dd></div>
              <div><dt>Próximo vencimento</dt><dd>{{ s.nextDueDate ? date(s.nextDueDate) : '—' }}</dd></div>
              <div><dt>CPF/CNPJ</dt><dd>{{ s.taxId }}</dd></div>
            </dl>
          }
        }

        @if (!d.subscription || d.subscription.state === 'Canceled') {
          @if (!d.enabled) {
            <p class="muted">A cobrança ainda não está ligada na Vitta. {{ tenantId() ? 'Configure o Asaas no .env (docs/cobranca.md).' : 'Fale com a equipe da Vitta para ativar.' }}</p>
          } @else if (canStart()) {
            <div class="start">
              <p class="quote">
                <strong>{{ money(d.quote.amount) }}</strong> {{ d.quote.cycle === 'Annual' ? 'por ano' : 'por mês' }} · plano {{ d.quote.planName }}
                @if (d.quote.founder) { <span class="badge badge--primary">Fundador</span> }
                <br /><span class="muted small">1º vencimento: {{ date(firstDue() || d.quote.firstDueDate) }}
                  @if (setupFee() > 0) { · implantação {{ money(setupFee()) }} (uma vez) }</span>
              </p>
              <div class="grid">
                <label class="field">CPF ou CNPJ de quem paga
                  <input [value]="taxId()" (input)="taxId.set($any($event.target).value)" inputmode="numeric" placeholder="000.000.000-00" maxlength="18" /></label>
                <label class="field">Forma de pagamento
                  <select (change)="method.set($any($event.target).value)">
                    @for (m of methods; track m) { <option [value]="m" [selected]="m === method()">{{ methodLabel[m] }}</option> }
                  </select></label>
                @if (tenantId()) {
                  <label class="field">Implantação (R$)
                    <input type="number" min="0" [value]="setupFee()" (input)="setupFee.set(+$any($event.target).value)" /></label>
                  <label class="field">1º vencimento
                    <input type="date" [value]="firstDue() || d.quote.firstDueDate" (input)="firstDue.set($any($event.target).value)" /></label>
                }
              </div>
              <p class="muted small">O pagamento é feito na página segura do {{ d.mode === 'Simulated' ? 'gateway' : 'Asaas' }} (Pix, boleto ou cartão). O Vitta não guarda dados de cartão.</p>
              @if (error(); as e) { <div class="alert alert--danger"><vt-icon name="alert" [size]="18" /><span>{{ e }}</span></div> }
              <div class="form-actions">
                <button class="btn btn--primary" type="button" (click)="start()" [disabled]="busy()">{{ busy() ? 'Ativando…' : d.subscription ? 'Reativar assinatura' : 'Ativar assinatura' }}</button>
              </div>
            </div>
          } @else {
            <p class="muted">Peça ao administrador da corretora para ativar a assinatura.</p>
          }
        }

        @if (d.invoices.length) {
          <h3>Faturas</h3>
          <ul class="invoices">
            @for (i of d.invoices; track i.id) {
              <li [class.overdue]="i.status === 'Overdue'">
                <div class="inv-main">
                  <strong>{{ i.description }}</strong>
                  <span class="muted small">vence {{ date(i.dueDate) }}@if (i.paidAt) { · paga {{ dateTime(i.paidAt) }} }</span>
                </div>
                <span class="amount">{{ money(i.amount) }}</span>
                <span [class]="'badge ' + invoiceBadge(i)">{{ invoiceLabel[i.status] }}</span>
                <span class="inv-actions">
                  @if (i.payUrl && (i.status === 'Pending' || i.status === 'Overdue')) {
                    <a class="btn btn--sm btn--primary" [href]="i.payUrl" target="_blank" rel="noopener">Pagar</a>
                  } @else if (i.payUrl && i.status === 'Paid') {
                    <a class="btn btn--sm btn--ghost" [href]="i.payUrl" target="_blank" rel="noopener">Recibo</a>
                  }
                  @if (i.serviceInvoiceUrl) { <a class="btn btn--sm btn--ghost" [href]="i.serviceInvoiceUrl" target="_blank" rel="noopener">Nota fiscal</a> }
                  @if (tenantId() && d.mode === 'Simulated' && (i.status === 'Pending' || i.status === 'Overdue')) {
                    <button class="btn btn--sm btn--ghost" type="button" (click)="simulate(i, 'Paid')">Simular pago</button>
                    @if (i.status === 'Pending') { <button class="btn btn--sm btn--ghost" type="button" (click)="simulate(i, 'Overdue')">Simular vencida</button> }
                  }
                </span>
              </li>
            }
          </ul>
        }

        @if (tenantId() && d.subscription && d.subscription.state !== 'Canceled') {
          <div class="form-actions">
            <button class="btn btn--ghost danger" type="button" (click)="cancel()" [disabled]="busy()">Cancelar assinatura</button>
          </div>
        }
      } @else if (failed()) {
        <p class="muted">Não foi possível carregar a cobrança.</p>
      } @else {
        <div class="skeleton" style="height: 6rem"></div>
      }
    </section>
  `,
  styles: `
    .billing { display: grid; gap: 0.8rem; }
    .head { display: flex; align-items: center; gap: 0.5rem; flex-wrap: wrap; h2 { margin: 0; margin-right: auto; display: flex; gap: 0.4rem; align-items: center; } }
    h3 { margin: 0.4rem 0 0; font-size: 0.95rem; }
    .facts { display: grid; grid-template-columns: repeat(auto-fit, minmax(10rem, 1fr)); gap: 0.6rem 1rem; margin: 0;
      dt { font-size: max(0.75rem, var(--vt-fmin)); color: var(--vt-muted); } dd { margin: 0.1rem 0 0; font-weight: 600; } }
    .start { display: grid; gap: 0.6rem; }
    .quote { margin: 0; strong { font-size: 1.35rem; font-variant-numeric: tabular-nums; } }
    .grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(12rem, 1fr)); gap: 0.7rem; }
    .invoices { list-style: none; margin: 0; padding: 0; display: grid; }
    .invoices li { display: grid; grid-template-columns: minmax(0, 1fr) auto auto auto; gap: 0.7rem; align-items: center; padding: 0.6rem 0; border-bottom: 1px solid var(--vt-border); }
    .invoices li:last-child { border-bottom: 0; }
    .invoices li.overdue .amount { color: var(--vt-danger); }
    .inv-main { display: grid; min-width: 0; }
    .amount { font-weight: 650; font-variant-numeric: tabular-nums; white-space: nowrap; }
    .inv-actions { display: flex; gap: 0.3rem; justify-content: flex-end; flex-wrap: wrap; }
    .danger { color: var(--vt-danger); }
    @media (max-width: 640px) {
      .invoices li { grid-template-columns: minmax(0, 1fr) auto; }
      .inv-actions { grid-column: 1 / -1; justify-content: flex-start; }
    }
  `,
})
export class BillingPanel {
  private readonly api = inject(BillingApi);
  private readonly toast = inject(ToastService);

  /** Corretora (área da Vitta). Vazio = a corretora logada. */
  readonly tenantId = input<string | null>(null);
  /** A corretora pode ativar (só administradores). */
  readonly canStart = input(true);

  protected readonly data = signal<BillingDto | null>(null);
  protected readonly failed = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly taxId = signal('');
  protected readonly method = signal<PaymentMethod>('Undefined');
  protected readonly setupFee = signal(0);
  protected readonly firstDue = signal('');
  protected readonly money = formatBrl;
  protected readonly stateLabel = BILLING_STATE_LABELS;
  protected readonly invoiceLabel = INVOICE_STATUS_LABELS;
  protected readonly methodLabel = PAYMENT_METHOD_LABELS;
  protected readonly cycleLabel = BILLING_CYCLE_LABELS;
  protected readonly methods: PaymentMethod[] = ['Undefined', 'Pix', 'Boleto', 'CreditCard'];

  constructor() {
    effect(() => {
      const id = this.tenantId();
      untracked(() => this.load(id));
    });
  }

  private load(id: string | null): void {
    const req: Observable<BillingDto> = id ? this.api.ofTenant(id) : this.api.mine();
    req.subscribe({
      next: d => { this.data.set(d); this.setupFee.set(d.quote.setupFee); },
      error: () => this.failed.set(true),
    });
  }

  protected start(): void {
    if (!validTaxId(this.taxId())) { this.error.set('Informe um CPF ou CNPJ válido.'); return; }
    this.busy.set(true);
    this.error.set(null);
    const id = this.tenantId();
    const input = { method: this.method(), taxId: this.taxId(), setupFee: id ? this.setupFee() : null, firstDueDate: id ? this.firstDue() || null : null };
    (id ? this.api.startTenant(id, input) : this.api.startMine(input)).subscribe({
      next: d => { this.busy.set(false); this.data.set(d); this.toast.success('Assinatura ativada. As faturas aparecem abaixo.'); },
      error: err => { this.busy.set(false); this.error.set(problemMessage(err, 'Não foi possível ativar a assinatura.')); },
    });
  }

  protected cancel(): void {
    const reason = prompt('Motivo do cancelamento (opcional). A corretora fica só leitura e nenhum dado é apagado.');
    if (reason === null) return;
    this.busy.set(true);
    this.api.cancelTenant(this.tenantId()!, reason.trim() || null).subscribe({
      next: () => { this.busy.set(false); this.toast.success('Assinatura cancelada.'); this.load(this.tenantId()); },
      error: err => { this.busy.set(false); this.toast.error(err, 'Não foi possível cancelar.'); },
    });
  }

  protected simulate(i: InvoiceDto, status: 'Paid' | 'Overdue'): void {
    this.api.simulate(i.id, status).subscribe({
      next: () => { this.toast.success(status === 'Paid' ? 'Pagamento simulado.' : 'Vencimento simulado.'); this.load(this.tenantId()); },
      error: err => this.toast.error(err, 'Não foi possível simular.'),
    });
  }

  protected stateBadge(state: string): string {
    return ({ Ok: 'badge--success', Warning: 'badge--warning', ReadOnly: 'badge--danger', Canceled: '' } as Record<string, string>)[state] ?? '';
  }

  protected invoiceBadge(i: InvoiceDto): string {
    return { Pending: 'badge--info', Paid: 'badge--success', Overdue: 'badge--danger', Canceled: '', Refunded: '' }[i.status];
  }

  protected date(iso: string): string {
    return new Date(iso.length === 10 ? iso + 'T12:00:00' : iso).toLocaleDateString('pt-BR');
  }

  protected dateTime(iso: string): string {
    return new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' });
  }
}
