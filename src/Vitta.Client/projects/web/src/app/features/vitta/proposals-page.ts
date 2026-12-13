import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { formatBrl, PROPOSAL_STATUS_LABELS, ProposalApi, ProposalListItemDto } from '@vitta/core';
import { EmptyState } from '../../shared/empty-state';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast.service';
import { ago } from './vitta-shared';

type Filter = 'all' | 'open' | 'accepted' | 'declined' | 'expired';

/** Propostas enviadas pela equipe da Vitta: status, validade e atalhos (apresentação e nova proposta). */
@Component({
  selector: 'vt-proposals-page',
  imports: [Icon, RouterLink, EmptyState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page">
      <div class="page-header">
        <div><h1>Propostas</h1><p class="subtitle">Apresente o Vitta, envie a proposta por e-mail ou WhatsApp e acompanhe a resposta.</p></div>
        <div class="header-actions">
          <a class="btn" routerLink="/apresentacao"><vt-icon name="image" [size]="16" /> Apresentação</a>
          <a class="btn btn--primary" routerLink="/vitta/propostas/nova"><vt-icon name="plus" [size]="16" /> Nova proposta</a>
        </div>
      </div>

      <div class="tabs filter" role="tablist">
        @for (f of filters; track f.key) {
          <button type="button" role="tab" [class.active]="filter() === f.key" [attr.aria-selected]="filter() === f.key" (click)="filter.set(f.key)">
            {{ f.label }} <span class="count">{{ count(f.key) }}</span></button>
        }
      </div>

      @if (loading()) {
        <div class="card skeleton" style="height: 12rem"></div>
      } @else if (visible().length === 0) {
        <div class="card"><vt-empty-state icon="clipboard" title="Nenhuma proposta" text="Use Nova proposta: o porte e o preço são sugeridos sozinhos." /></div>
      } @else {
        <div class="card table-card table-wrap">
          <table class="responsive">
            <thead><tr><th>Nº</th><th>Corretora</th><th>Plano</th><th class="num">Valor</th><th>Situação</th><th>Validade</th><th></th></tr></thead>
            <tbody>
              @for (p of visible(); track p.id) {
                <tr>
                  <td data-label="Nº" class="mono">{{ p.number }}</td>
                  <td data-label="Corretora"><div><a class="primary-cell" [routerLink]="['/vitta/propostas', p.id]">{{ p.brokerName }}</a><br /><small class="muted">{{ p.contactName }}</small></div></td>
                  <td data-label="Plano">{{ p.planName }}@if (p.founder) { <span class="badge badge--primary">Fundador</span> }</td>
                  <td data-label="Valor" class="num">{{ money(p.monthlyTotal) }}/mês</td>
                  <td data-label="Situação">
                    <div>@if (p.expired) { <span class="badge badge--danger">Vencida</span> }
                    @else { <span [class]="'badge ' + badge(p)">{{ statusLabel[p.status] }}</span> }
                    <br /><small class="muted">{{ when(p) }}</small></div>
                  </td>
                  <td data-label="Validade">{{ date(p.validUntil) }}</td>
                  <td class="actions"><a class="btn btn--sm btn--ghost" [routerLink]="['/vitta/propostas', p.id]">Abrir</a></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </div>
  `,
  styleUrl: './vitta-styles.scss',
  styles: `
    .header-actions { display: flex; gap: 0.5rem; flex-wrap: wrap; }
    .filter { margin-bottom: 1rem; flex-wrap: wrap; .count { opacity: 0.6; margin-left: 0.2rem; } }
    .table-card { padding: 0; }
    .mono { font-variant-numeric: tabular-nums; white-space: nowrap; }
    .badge { margin-left: 0.3rem; }
    td > div { display: inline-block; }
  `,
})
export class ProposalsPage {
  private readonly api = inject(ProposalApi);
  private readonly toast = inject(ToastService);

  protected readonly list = signal<ProposalListItemDto[]>([]);
  protected readonly loading = signal(true);
  protected readonly filter = signal<Filter>('all');
  protected readonly statusLabel = PROPOSAL_STATUS_LABELS;
  protected readonly money = formatBrl;
  protected readonly filters: { key: Filter; label: string }[] = [
    { key: 'all', label: 'Todas' }, { key: 'open', label: 'Em aberto' }, { key: 'accepted', label: 'Aceitas' },
    { key: 'declined', label: 'Recusadas' }, { key: 'expired', label: 'Vencidas' },
  ];
  protected readonly visible = computed(() => this.list().filter(p => this.matches(p, this.filter())));

  constructor() {
    this.api.list().subscribe({
      next: l => { this.list.set(l); this.loading.set(false); },
      error: err => { this.loading.set(false); this.toast.error(err, 'Não foi possível carregar as propostas.'); },
    });
  }

  protected count(f: Filter): number {
    return this.list().filter(p => this.matches(p, f)).length;
  }

  private matches(p: ProposalListItemDto, f: Filter): boolean {
    switch (f) {
      case 'open': return !p.expired && (p.status === 'Draft' || p.status === 'Sent' || p.status === 'Viewed');
      case 'accepted': return p.status === 'Accepted';
      case 'declined': return p.status === 'Declined';
      case 'expired': return p.expired;
      default: return true;
    }
  }

  protected badge(p: ProposalListItemDto): string {
    return { Draft: '', Sent: 'badge--info', Viewed: 'badge--warning', Accepted: 'badge--success', Declined: 'badge--danger' }[p.status];
  }

  protected when(p: ProposalListItemDto): string {
    if (p.decidedAt) return ago(p.decidedAt);
    if (p.viewedAt) return `vista ${ago(p.viewedAt)}`;
    if (p.sentAt) return `enviada ${ago(p.sentAt)}`;
    return `criada ${ago(p.createdAt)}`;
  }

  protected date(iso: string): string {
    return new Date(iso + 'T12:00:00').toLocaleDateString('pt-BR');
  }
}
