import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AiConnectionTest, AiSettingsInput, PlatformAiDto, PlatformApi, problemMessage, UsageReportDto } from '@vitta/core';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast.service';
import { AiChoicePicker } from './ai-choice-picker';
import { compact, num } from './vitta-shared';

/** IA da plataforma: padrao da Vitta, excecoes por corretora e consumo do mes. */
@Component({
  selector: 'vt-vitta-ai',
  imports: [Icon, RouterLink, AiChoicePicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page">
      <div class="page-header">
        <div><h1>Inteligência artificial</h1>
          <p class="subtitle">A Vitta escolhe a IA de todas as corretoras. As chaves ficam só no .env do servidor.</p></div>
      </div>

      <div class="grid-2">
        <section class="card block">
          <h2><vt-icon name="sparkles" [size]="18" /> IA padrão</h2>
          @if (data(); as d) {
            @if (!d.serviceOnline) {
              <div class="alert alert--warning"><vt-icon name="alert" [size]="18" /><span>O serviço de IA não respondeu. Você ainda pode salvar a escolha.</span></div>
            }
            <p class="muted small">
              @if (d.default) { Escolha salva: <strong>{{ d.default.provider }} / {{ d.default.model }}</strong> ({{ d.default.effort }}). }
              @else { Sem escolha salva: vale o padrão do serviço de IA (provedor com chave no .env). }
            </p>
            <vt-ai-choice-picker [providers]="d.providers" [value]="d.default" (changed)="choice.set($event); test.set(null)" />
            @if (test(); as t) {
              <div class="alert" [class.alert--success]="t.ok" [class.alert--danger]="!t.ok">
                <vt-icon [name]="t.ok ? 'check' : 'alert'" [size]="18" />
                <span>{{ t.message }}@if (t.latencyMs != null) { — respondeu em {{ (t.latencyMs / 1000).toFixed(1) }} s }</span>
              </div>
            }
            <div class="form-actions">
              @if (d.default) { <button class="btn btn--ghost" type="button" (click)="reset()" [disabled]="saving()">Voltar ao padrão do serviço</button> }
              <button class="btn" type="button" (click)="runTest()" [disabled]="testing() || !choice()"><vt-icon name="refresh" [size]="16" /> {{ testing() ? 'Testando…' : 'Testar' }}</button>
              <button class="btn btn--primary" type="button" (click)="save()" [disabled]="saving() || !choice()"><vt-icon name="check" [size]="16" /> {{ saving() ? 'Salvando…' : 'Salvar' }}</button>
            </div>
          } @else { <div class="skeleton" style="height: 12rem"></div> }
        </section>

        <section class="card block">
          <h2><vt-icon name="building" [size]="18" /> Exceções por corretora</h2>
          <p class="muted small">Para dar outro modelo a uma corretora, abra o detalhe dela e marque "Usar uma exceção".</p>
          @if (data()?.overrides?.length) {
            <ul class="list">
              @for (o of data()!.overrides; track o.tenantId) {
                <li><a class="grow" [routerLink]="['/vitta/corretoras', o.tenantId]">{{ o.tenantName }}</a>
                  <span class="badge">{{ o.choice.provider }} / {{ o.choice.model }} · {{ o.choice.effort }}</span></li>
              }
            </ul>
          } @else { <p class="muted small">Nenhuma: todas usam a IA padrão.</p> }
        </section>
      </div>

      <section class="card card--flush sections">
        <div class="card__header usage-head">
          <h2><vt-icon name="trending-up" [size]="18" /> Consumo por corretora</h2>
          <input type="month" [value]="month()" (change)="changeMonth($any($event.target).value)" aria-label="Mês" />
        </div>
        @if (usage(); as u) {
          <p class="muted small pad">No mês: <strong>{{ num(u.aiCalls) }}</strong> chamada(s) de IA, {{ compact(u.inputTokens) }} tokens de entrada,
            {{ compact(u.outputTokens) }} de saída e <strong>{{ num(u.emails) }}</strong> e-mail(s).</p>
          <div class="table-wrap">
            <table class="responsive">
              <thead><tr><th>Corretora</th><th class="num">Chamadas de IA</th><th class="num">Tokens (entrada / saída)</th><th class="num">E-mails</th><th>Detalhe</th></tr></thead>
              <tbody>
                @for (t of u.tenants; track t.tenantId ?? t.tenantName) {
                  <tr>
                    <td data-label="Corretora">@if (t.tenantId) { <a [routerLink]="['/vitta/corretoras', t.tenantId]">{{ t.tenantName }}</a> } @else { {{ t.tenantName }} }</td>
                    <td data-label="Chamadas de IA" class="num">{{ num(t.aiCalls) }}</td>
                    <td data-label="Tokens" class="num">{{ compact(t.inputTokens) }} / {{ compact(t.outputTokens) }}</td>
                    <td data-label="E-mails" class="num">{{ num(t.emails) }}</td>
                    <td data-label="Detalhe" class="small muted">{{ detail(t.items) }}</td>
                  </tr>
                } @empty {
                  <tr><td colspan="5" class="muted">Nenhum uso registrado neste mês.</td></tr>
                }
              </tbody>
            </table>
          </div>
        } @else { <div class="skeleton" style="height: 6rem; margin: 1rem"></div> }
      </section>
    </div>
  `,
  styleUrl: './vitta-styles.scss',
  styles: `.pad { padding: 0 1.25rem; margin: 0.4rem 0 0.6rem; } .usage-head { display: flex; justify-content: space-between; align-items: center; gap: 1rem; flex-wrap: wrap; }
    .usage-head input { max-width: 11rem; }`,
})
export class VittaAi {
  private readonly api = inject(PlatformApi);
  private readonly toast = inject(ToastService);

  protected readonly data = signal<PlatformAiDto | null>(null);
  protected readonly usage = signal<UsageReportDto | null>(null);
  protected readonly choice = signal<AiSettingsInput | null>(null);
  protected readonly test = signal<AiConnectionTest | null>(null);
  protected readonly saving = signal(false);
  protected readonly testing = signal(false);
  protected readonly month = signal(new Date().toISOString().slice(0, 7));
  protected readonly num = num;
  protected readonly compact = compact;
  protected readonly hasData = computed(() => !!this.data());

  constructor() {
    this.load();
    this.loadUsage();
  }

  private load(): void {
    this.api.ai().subscribe({ next: d => this.data.set(d), error: err => this.toast.error(err, 'Não foi possível carregar a IA.') });
  }

  private loadUsage(): void {
    this.usage.set(null);
    this.api.usage(`${this.month()}-01`).subscribe({ next: u => this.usage.set(u), error: err => this.toast.error(err, 'Não foi possível carregar o consumo.') });
  }

  protected changeMonth(value: string): void {
    if (!value) return;
    this.month.set(value);
    this.loadUsage();
  }

  protected detail(items: { label: string; count: number }[]): string {
    return items.map(i => `${i.label}: ${num(i.count)}`).join(' · ');
  }

  protected runTest(): void {
    const c = this.choice();
    if (!c) return;
    this.testing.set(true);
    this.api.testAi(c).subscribe({
      next: r => { this.test.set(r); this.testing.set(false); },
      error: err => { this.testing.set(false); this.toast.error(err, 'Não foi possível testar.'); },
    });
  }

  protected save(): void {
    const c = this.choice();
    if (!c) return;
    this.saving.set(true);
    this.api.saveAi(c).subscribe({
      next: () => { this.saving.set(false); this.toast.success('IA padrão salva para todas as corretoras.'); this.load(); },
      error: err => { this.saving.set(false); this.toast.error(problemMessage(err, 'Não foi possível salvar.')); },
    });
  }

  protected reset(): void {
    if (!confirm('Voltar ao padrão do serviço de IA (provedor com chave no .env)?')) return;
    this.saving.set(true);
    this.api.saveAi({ provider: null, model: null, effort: null }).subscribe({
      next: () => { this.saving.set(false); this.toast.success('Voltou ao padrão do serviço.'); this.load(); },
      error: err => { this.saving.set(false); this.toast.error(err, 'Não foi possível salvar.'); },
    });
  }
}
