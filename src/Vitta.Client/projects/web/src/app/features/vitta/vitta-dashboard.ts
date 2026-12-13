import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PlatformApi, PlatformDashboardDto, PlatformHealthDto, TENANT_STATUS_LABELS } from '@vitta/core';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast.service';
import { ago, compact, HEALTH_BADGE, HEALTH_LABEL, num, statusBadge } from './vitta-shared';

/** Painel da area da Vitta: corretoras, uso no mes, quem esta parado e a saude da plataforma. */
@Component({
  selector: 'vt-vitta-dashboard',
  imports: [Icon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page">
      <div class="page-header">
        <div>
          <h1>Área da Vitta</h1>
          <p class="subtitle">Como estão as corretoras e a plataforma hoje.</p>
        </div>
        <a class="btn btn--primary" routerLink="/vitta/corretoras"><vt-icon name="building" [size]="18" /> Corretoras</a>
      </div>

      @if (data(); as d) {
        <div class="kpis">
          <a class="card kpi kpi--highlight" routerLink="/vitta/corretoras">
            <span class="kpi__icon"><vt-icon name="building" /></span>
            <div><span class="kpi__label">Corretoras ativas</span><strong class="kpi__value">{{ d.active }}</strong>
              <span class="kpi__hint">{{ d.trial }} em teste grátis · {{ d.suspended }} suspensa(s)</span></div>
          </a>
          <div class="card kpi"><span class="kpi__icon"><vt-icon name="user-plus" /></span>
            <div><span class="kpi__label">Novas neste mês</span><strong class="kpi__value">{{ d.newThisMonth }}</strong><span class="kpi__hint">{{ num(d.users) }} usuário(s) no total</span></div></div>
          <a class="card kpi" routerLink="/vitta/ia"><span class="kpi__icon"><vt-icon name="sparkles" /></span>
            <div><span class="kpi__label">IA neste mês</span><strong class="kpi__value">{{ num(d.aiCallsThisMonth) }}</strong><span class="kpi__hint">{{ compact(d.aiTokensThisMonth) }} tokens</span></div></a>
          <div class="card kpi"><span class="kpi__icon"><vt-icon name="mail" /></span>
            <div><span class="kpi__label">E-mails neste mês</span><strong class="kpi__value">{{ num(d.emailsThisMonth) }}</strong></div></div>
        </div>

        <div class="grid-2 sections">
          <section class="card block">
            <h2><vt-icon name="clock" [size]="18" /> Sem acesso há 15 dias ou mais</h2>
            @if (d.idleTenants.length === 0) {
              <p class="muted small">Todas as corretoras entraram nas últimas duas semanas.</p>
            } @else {
              <ul class="list">
                @for (t of d.idleTenants; track t.id) {
                  <li><a class="grow" [routerLink]="['/vitta/corretoras', t.id]">{{ t.name }}</a>
                    <span class="badge badge--warning">{{ ago(t.lastAccessAt) }}</span></li>
                }
              </ul>
            }
          </section>

          <section class="card block">
            <h2><vt-icon name="shield" [size]="18" /> Saúde da plataforma</h2>
            @if (health(); as h) {
              <ul class="list">
                @for (c of h.checks; track c.key) {
                  <li><span class="grow"><strong>{{ c.label }}</strong><br /><small class="muted">{{ c.detail }}</small></span>
                    <span [class]="'badge ' + healthBadge[c.status]">{{ healthLabel[c.status] }}</span></li>
                }
              </ul>
              <a routerLink="/vitta/saude" class="small">Ver detalhes</a>
            } @else { <div class="skeleton" style="height: 8rem"></div> }
          </section>
        </div>

        <section class="card card--flush sections">
          <div class="card__header"><h2><vt-icon name="trending-up" [size]="18" /> Uso nos últimos 30 dias</h2></div>
          <p class="muted small pad">Total: {{ d.last30Days.imports }} importação(ões), {{ d.last30Days.policiesCreated }} apólice(s) nova(s),
            {{ d.last30Days.analyses }} análise(s) e {{ d.last30Days.aiPosts }} post(s) com IA.</p>
          <div class="table-wrap">
            <table class="responsive">
              <thead><tr><th>Corretora</th><th>Situação</th><th>Último acesso</th><th class="num">Importações</th><th class="num">Apólices novas</th><th class="num">Análises</th><th class="num">Posts IA</th><th class="num">IA no mês</th><th class="num">E-mails</th></tr></thead>
              <tbody>
                @for (t of d.tenants; track t.id) {
                  <tr>
                    <td data-label="Corretora"><a [routerLink]="['/vitta/corretoras', t.id]">{{ t.name }}</a></td>
                    <td data-label="Situação"><span [class]="'badge ' + statusBadge(t.status)">{{ statusLabels[t.status] }}</span></td>
                    <td data-label="Último acesso" class="nowrap">{{ ago(t.lastAccessAt) }}</td>
                    <td data-label="Importações" class="num">{{ t.activity.imports }}</td>
                    <td data-label="Apólices novas" class="num">{{ t.activity.policiesCreated }}</td>
                    <td data-label="Análises" class="num">{{ t.activity.analyses }}</td>
                    <td data-label="Posts IA" class="num">{{ t.activity.aiPosts }}</td>
                    <td data-label="IA no mês" class="num">{{ num(t.aiCalls) }}</td>
                    <td data-label="E-mails" class="num">{{ num(t.emails) }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </section>
      } @else {
        <div class="kpis">@for (i of [1, 2, 3, 4]; track i) { <div class="card kpi"><div class="skeleton" style="height: 2.6rem"></div></div> }</div>
      }
    </div>
  `,
  styleUrl: './vitta-styles.scss',
  styles: `a.kpi { text-decoration: none; color: inherit; } .pad { padding: 0 1.25rem; margin: 0.4rem 0 0.6rem; }`,
})
export class VittaDashboard {
  private readonly api = inject(PlatformApi);
  protected readonly data = signal<PlatformDashboardDto | null>(null);
  protected readonly health = signal<PlatformHealthDto | null>(null);
  protected readonly statusLabels = TENANT_STATUS_LABELS;
  protected readonly healthBadge = HEALTH_BADGE;
  protected readonly healthLabel = HEALTH_LABEL;
  protected readonly statusBadge = statusBadge;
  protected readonly ago = ago;
  protected readonly num = num;
  protected readonly compact = compact;

  constructor() {
    const toast = inject(ToastService);
    this.api.dashboard().subscribe({ next: d => this.data.set(d), error: err => toast.error(err, 'Não foi possível carregar o painel.') });
    this.api.health().subscribe({ next: h => this.health.set(h), error: () => undefined });
  }
}
