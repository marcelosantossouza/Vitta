import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { ANALYSIS_FREQUENCY_LABELS, BILLING_CYCLE_LABELS, TENANT_MODULE_LABELS, TenantModule, formatBrl, MyPlanDto, PlanApi, PlanMonthDto, policyLimitLabel } from '@vitta/core';
import { AccountCard } from '../../shared/account-card';
import { BillingPanel } from '../../shared/billing-panel';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast.service';

const MONTHS = ['jan', 'fev', 'mar', 'abr', 'mai', 'jun', 'jul', 'ago', 'set', 'out', 'nov', 'dez'];

/** Meu plano (#18): plano atual, uso contra os limites, preço e os planos disponíveis. */
@Component({
  selector: 'vt-my-plan',
  imports: [Icon, BillingPanel, AccountCard],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './my-plan.html',
  styleUrl: './my-plan.scss',
})
export class MyPlan {
  private readonly api = inject(PlanApi);
  private readonly toast = inject(ToastService);

  protected readonly data = signal<MyPlanDto | null>(null);
  protected readonly money = formatBrl;
  protected readonly freqLabel = ANALYSIS_FREQUENCY_LABELS;
  protected readonly cycleLabel = BILLING_CYCLE_LABELS;
  protected readonly limitLabel = policyLimitLabel;
  protected readonly hovered = signal<number | null>(null);
  protected readonly showTable = signal(false);
  /** Veio de um recurso fora do plano (guarda de rota). */
  protected readonly blocked = (() => {
    const m = inject(ActivatedRoute).snapshot.queryParamMap.get('recurso') as TenantModule | null;
    return m && TENANT_MODULE_LABELS[m] ? TENANT_MODULE_LABELS[m] : null;
  })();

  /** Medidores: uso contra o limite; a cor carrega a gravidade (sempre com texto). */
  protected readonly meters = computed(() => {
    const s = this.data()?.status;
    if (!s) return [];
    const meter = (label: string, value: number, max: number | null, unit: string, over: string) => {
      const ratio = max ? value / max : 0;
      const level = !max ? 'ok' : ratio > 1 ? 'danger' : ratio >= 0.9 ? 'warning' : 'ok';
      return { label, value, max, unit, pct: max ? Math.min(100, ratio * 100) : 0, level, note: level === 'danger' ? over : level === 'warning' ? 'Perto do limite' : null };
    };
    return [
      meter('Apólices ativas', s.activePolicies, s.maxPolicies, 'apólices', 'Acima do limite do plano (só aviso, nada é bloqueado)'),
      meter('Usuários', s.users, s.includedUsers, 'usuários', `${s.price?.extraUsers ?? 0} usuário(s) extra(s) na mensalidade`),
    ];
  });

  /** Histórico de apólices ativas (barras) com o limite do plano (linha tracejada). */
  protected readonly chart = computed(() => {
    const s = this.data()?.status;
    if (!s || s.history.length === 0) return null;
    const w = 560, h = 180, left = 8, right = 92, top = 16, bottom = 28;
    const max = Math.max(1, s.maxPolicies ?? 0, ...s.history.map(m => m.activePolicies)) * 1.12;
    const plotW = w - left - right, plotH = h - top - bottom;
    const slot = plotW / s.history.length;
    const barW = Math.min(44, slot - 2 * 2 - 12);
    const y = (v: number) => top + plotH - (v / max) * plotH;
    const bars = s.history.map((m, i) => {
      const x = left + i * slot + (slot - barW) / 2;
      const by = y(m.activePolicies);
      const bh = top + plotH - by;
      return { m, i, x, y: by, w: barW, h: bh, label: this.monthLabel(m), cx: x + barW / 2, slotX: left + i * slot, slotW: slot };
    });
    return { w, h, top, bottom, left, right, plotH, bars, limitY: s.maxPolicies ? y(s.maxPolicies) : null, limit: s.maxPolicies, baseY: top + plotH };
  });

  constructor() {
    this.api.mine().subscribe({ next: d => this.data.set(d), error: err => this.toast.error(err, 'Não foi possível carregar o seu plano.') });
  }

  protected monthLabel(m: PlanMonthDto): string {
    const [y, mo] = m.month.split('-').map(Number);
    return `${MONTHS[mo - 1]}/${String(y).slice(2)}`;
  }

  /** Barra com topo arredondado (4px) e base reta no eixo. */
  protected barPath(b: { x: number; y: number; w: number; h: number }): string {
    if (b.h <= 0) return '';
    const r = Math.min(4, b.h, b.w / 2);
    return `M${b.x},${b.y + b.h} V${b.y + r} Q${b.x},${b.y} ${b.x + r},${b.y} H${b.x + b.w - r} Q${b.x + b.w},${b.y} ${b.x + b.w},${b.y + r} V${b.y + b.h} Z`;
  }

  protected date(iso: string | null): string {
    return iso ? new Date(iso.length === 10 ? iso + 'T12:00:00' : iso).toLocaleDateString('pt-BR') : '';
  }
}
