import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import {
  formatCurrency, InsurerDto, InsurersApi, MonthPointDto, occurrenceCategoryLabel, PortfolioMetricsApi, PortfolioMetricsDto, variation,
} from '@vitta/core';
import { BarList, BarRow, ColumnChart, ColumnSeries, LineChart, LinePoint, SERIES_COLORS } from '../../shared/charts';
import { EmptyState } from '../../shared/empty-state';
import { Icon } from '../../shared/icon';
import { BrlPipe, IsoDatePipe, MonthPipe } from '../../shared/pipes';
import { ToastService } from '../../shared/toast.service';

const MONTHS = ['jan', 'fev', 'mar', 'abr', 'mai', 'jun', 'jul', 'ago', 'set', 'out', 'nov', 'dez'];

/** "2026-12-01" → "dez/26" (eixo dos gráficos). */
export function shortMonth(iso: string): string {
  const [y, m] = iso.split('-');
  return `${MONTHS[Number(m) - 1]}/${y.slice(2)}`;
}

/** Valor compacto para eixo: R$ 950 · R$ 12 mil · R$ 1,2 mi. */
export function compactBrl(v: number): string {
  const a = Math.abs(v);
  if (a >= 1_000_000) return `R$ ${(v / 1_000_000).toLocaleString('pt-BR', { maximumFractionDigits: 1 })} mi`;
  if (a >= 1_000) return `R$ ${(v / 1_000).toLocaleString('pt-BR', { maximumFractionDigits: 1 })} mil`;
  return `R$ ${Math.round(v).toLocaleString('pt-BR')}`;
}

const brl = (v: number) => formatCurrency(v);
const count = (v: number) => v.toLocaleString('pt-BR');

/** Cores fixas por série (a cor segue a série, nunca a posição). */
const FLOW = {
  entered: SERIES_COLORS[0],
  loss: SERIES_COLORS[1],
  deferred: SERIES_COLORS[2],
  unexplained: SERIES_COLORS[3],
};

/** Dashboard da carteira: evolução, entradas x saídas, comissão, divisão e rankings (números da mesma base da análise com IA). */
@Component({
  selector: 'vt-portfolio-dashboard',
  imports: [RouterLink, Icon, EmptyState, BrlPipe, IsoDatePipe, MonthPipe, LineChart, ColumnChart, BarList],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './portfolio-dashboard.html',
  styleUrl: './portfolio-dashboard.scss',
})
export class PortfolioDashboard implements OnInit {
  private readonly api = inject(PortfolioMetricsApi);
  private readonly insurersApi = inject(InsurersApi);
  private readonly toast = inject(ToastService);

  protected readonly insurers = signal<InsurerDto[]>([]);
  protected readonly insurerId = signal<string | null>(null);
  protected readonly months = signal<6 | 12>(6);
  protected readonly loading = signal(true);
  protected readonly data = signal<PortfolioMetricsDto | null>(null);
  protected readonly showTable = signal(false);

  protected readonly brl = brl;
  protected readonly compact = compactBrl;
  protected readonly count = count;
  protected readonly flow = FLOW;
  protected readonly categoryLabel = occurrenceCategoryLabel;

  protected readonly series = computed(() => this.data()?.series ?? []);
  protected readonly labels = computed(() => this.series().map(p => shortMonth(p.month)));

  protected readonly premiumLine = computed<LinePoint[]>(() => this.series().map(p => ({ label: shortMonth(p.month), value: p.premium })));
  protected readonly ticketLine = computed<LinePoint[]>(() => this.series().map(p => ({ label: shortMonth(p.month), value: p.averageTicket })));

  protected readonly hasCommission = computed(() => this.series().some(p => p.commission !== null));
  protected readonly commissionSeries = computed<ColumnSeries[]>(() => [
    { key: 'commission', label: 'Comissão', color: SERIES_COLORS[0], values: this.series().map(p => p.commission ?? 0) },
  ]);

  protected readonly flowSeries = computed<ColumnSeries[]>(() => {
    const s = this.series();
    return [
      { key: 'entered', label: 'Entradas', color: FLOW.entered, values: s.map(p => p.entered) },
      { key: 'loss', label: 'Perda real', color: FLOW.loss, values: s.map(p => p.leftLoss), negative: true },
      { key: 'deferred', label: 'Adiamento (volta depois)', color: FLOW.deferred, values: s.map(p => p.leftDeferred), negative: true },
      { key: 'unexplained', label: 'Sem explicação', color: FLOW.unexplained, values: s.map(p => p.leftUnexplained), negative: true },
    ];
  });

  /** Saídas do mês atual por categoria, com a cor do tipo (perda, adiamento ou sem explicação). */
  protected readonly exitRows = computed<BarRow[]>(() => {
    const d = this.data();
    if (!d) return [];
    const byCommission = d.rankedBy === 'commission';
    return d.exitsByCategory.map(g => ({
      label: g.category ? this.categoryLabel(g.category) : 'Sem explicação',
      value: g.count,
      valueText: `${g.count}${byCommission && g.commission ? ` · ${brl(g.commission)}` : ''}`,
      color: g.impact === 'Loss' ? FLOW.loss : g.impact === 'Deferral' ? FLOW.deferred : FLOW.unexplained,
      note: g.impact === 'Loss' ? 'Perda real' : g.impact === 'Deferral' ? 'Adiamento' : 'Sem explicação',
    }));
  });

  protected readonly insurerRows = computed<BarRow[]>(() => this.shareRows(this.data()?.byInsurer ?? []));
  protected readonly productRows = computed<BarRow[]>(() => this.shareRows(this.data()?.byProduct ?? []));

  ngOnInit(): void {
    this.insurersApi.list().subscribe({ next: list => this.insurers.set(list), error: () => this.insurers.set([]) });
    this.load();
  }

  protected setInsurer(id: string): void {
    this.insurerId.set(id || null);
    this.load();
  }

  protected setMonths(months: 6 | 12): void {
    if (this.months() === months) return;
    this.months.set(months);
    this.load();
  }

  private load(): void {
    this.loading.set(true);
    this.api.get(this.insurerId(), this.months()).subscribe({
      next: d => {
        this.data.set(d);
        this.loading.set(false);
      },
      error: err => {
        this.loading.set(false);
        this.toast.error(err, 'Não foi possível carregar o Dashboard.');
      },
    });
  }

  private shareRows(list: PortfolioMetricsDto['byInsurer']): BarRow[] {
    return list.map(s => ({
      label: s.label,
      value: s.percent,
      valueText: `${s.percent.toLocaleString('pt-BR', { maximumFractionDigits: 1 })}%`,
      note: `${s.policies} apólice(s) · prêmio ${brl(s.premium)}${s.commission !== null ? ` · comissão ${brl(s.commission)}` : ''}`,
    }));
  }

  /** "+5,2%" em relação ao mês anterior (nulo sem base). */
  protected delta(current: number | null | undefined, previous: number | null | undefined): { up: boolean; down: boolean; text: string } | null {
    if (current === null || current === undefined || previous === null || previous === undefined || previous === 0) return null;
    const v = variation(current, previous);
    if (v.percent === null) return null;
    const sign = v.diff > 0 ? '+' : v.diff < 0 ? '−' : '';
    return { up: v.diff > 0, down: v.diff < 0, text: `${sign}${Math.abs(v.percent).toLocaleString('pt-BR', { maximumFractionDigits: 1 })}% no mês` };
  }

  protected exits(p: MonthPointDto): number {
    return p.leftLoss + p.leftDeferred + p.leftUnexplained;
  }

  protected short(iso: string): string {
    return shortMonth(iso);
  }
}
