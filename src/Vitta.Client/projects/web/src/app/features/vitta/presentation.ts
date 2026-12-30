import { ChangeDetectionStrategy, Component, computed, effect, ElementRef, HostListener, inject, signal, viewChild } from '@angular/core';
import { Router } from '@angular/router';
import { ANALYSIS_FREQUENCY_LABELS, formatBrl, PlanCatalog, PlatformApi, policyLimitLabel, TENANT_MODULE_LABELS } from '@vitta/core';
import { BarList, BarRow, ColumnChart, ColumnSeries, LineChart, LinePoint, SERIES_COLORS } from '../../shared/charts';
import { Icon, IconName } from '../../shared/icon';
import { Logo } from '../../shared/logo';

/** Dados de exemplo (nunca de uma corretora real). */
const MONTHS = ['jan', 'fev', 'mar', 'abr', 'mai', 'jun', 'jul', 'ago', 'set', 'out', 'nov', 'dez'];
const ACTIVE = [1082, 1101, 1118, 1129, 1152, 1160, 1174, 1189, 1203, 1214, 1236, 1248];
const COMMISSION = [19840, 20120, 20410, 20380, 21050, 21300, 21720, 22040, 22310, 22650, 23050, 23410];
const LOST = [14, 11, 16, 12, 9, 13];
const DELAYED = [22, 18, 25, 19, 17, 21];

interface Slide {
  key: string;
  title: string;
}

/** Apresentação do Vitta para corretoras (tela cheia, setas do teclado). Gráficos são os mesmos das telas do sistema. */
@Component({
  selector: 'vt-presentation',
  imports: [Icon, Logo, LineChart, ColumnChart, BarList],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './presentation.html',
  styleUrl: './presentation.scss',
})
export class Presentation {
  private readonly router = inject(Router);
  protected readonly catalog = signal<PlanCatalog | null>(null);
  protected readonly index = signal(0);
  protected readonly money = formatBrl;
  protected readonly freq = ANALYSIS_FREQUENCY_LABELS;
  protected readonly moduleLabel = TENANT_MODULE_LABELS;
  protected readonly limitLabel = policyLimitLabel;

  protected readonly slides: Slide[] = [
    { key: 'cover', title: 'Vitta' },
    { key: 'problem', title: 'O problema' },
    { key: 'book', title: 'Carteira mês a mês' },
    { key: 'loss', title: 'Perda x adiamento' },
    { key: 'commission', title: 'Comissão' },
    { key: 'ai', title: 'Análise com IA' },
    { key: 'growth', title: 'Prospecção e indicações' },
    { key: 'social', title: 'Redes sociais com IA' },
    { key: 'gains', title: 'O que a corretora ganha' },
    { key: 'plans', title: 'Planos e preços' },
    { key: 'start', title: 'Como começar' },
  ];
  protected readonly current = computed(() => this.slides[this.index()]);
  protected readonly founderPlanName = computed(() => {
    const c = this.catalog();
    return c?.plans.find(p => p.tier === c.founderTier)?.name ?? '';
  });

  protected readonly problems: { icon: IconName; title: string; text: string }[] = [
    { icon: 'sheet', title: 'Uma planilha por seguradora', text: 'Todo mês, arquivos em formatos diferentes. Juntar tudo toma dias.' },
    { icon: 'trending-down', title: 'Saída sem explicação', text: 'Cancelou ou só atrasou? Sem saber, o cliente que dava para salvar vai embora.' },
    { icon: 'money', title: 'Comissão às cegas', text: 'Quanto entra no mês que vem? Só dá para saber quando o extrato chega.' },
    { icon: 'target', title: 'Pouco tempo para vender', text: 'O dia acaba na operação; prospecção e indicações ficam para depois.' },
  ];

  protected readonly gains: { icon: IconName; title: string; text: string }[] = [
    { icon: 'clock', title: 'Horas de volta no mês', text: 'A importação lê a planilha de cada seguradora e monta a carteira sozinha.' },
    { icon: 'shield', title: 'Menos clientes perdidos', text: 'Quem atrasou aparece antes de cancelar, com o contato a um clique.' },
    { icon: 'trending-up', title: 'Comissão previsível', text: 'Evolução mês a mês e por seguradora, sem esperar o extrato.' },
    { icon: 'users', title: 'Mais vendas', text: 'Funil de prospecção, indicações e página de captação no mesmo lugar.' },
  ];

  // Gráficos (dados de exemplo)
  protected readonly activePoints: LinePoint[] = MONTHS.map((m, i) => ({ label: m, value: ACTIVE[i] }));
  protected readonly commissionPoints: LinePoint[] = MONTHS.map((m, i) => ({ label: m, value: COMMISSION[i] }));
  protected readonly lossLabels = MONTHS.slice(6);
  protected readonly lossSeries: ColumnSeries[] = [
    { key: 'lost', label: 'Perdas (canceladas)', color: SERIES_COLORS[0], values: LOST },
    { key: 'delayed', label: 'Adiamentos (voltam a pagar)', color: SERIES_COLORS[1], values: DELAYED },
  ];
  protected readonly byInsurer: BarRow[] = [
    { label: 'Seguradora A', value: 8420, valueText: 'R$ 8.420' },
    { label: 'Seguradora B', value: 6150, valueText: 'R$ 6.150' },
    { label: 'Seguradora C', value: 4980, valueText: 'R$ 4.980' },
    { label: 'Seguradora D', value: 3860, valueText: 'R$ 3.860' },
  ];
  protected readonly funnel: BarRow[] = [
    { label: 'Novos', value: 64, valueText: '64' },
    { label: 'Contatados', value: 41, valueText: '41' },
    { label: 'Reunião', value: 18, valueText: '18' },
    { label: 'Proposta', value: 11, valueText: '11' },
    { label: 'Ganhos', value: 7, valueText: '7' },
  ];
  protected readonly num = (v: number) => v.toLocaleString('pt-BR');
  protected readonly brl = (v: number) => formatBrl(Math.round(v));
  protected readonly brlK = (v: number) => `R$ ${Math.round(v / 1000)} mil`;

  private readonly stage = viewChild<ElementRef<HTMLElement>>('stage');

  constructor() {
    // Cada slide abre do comeco, mesmo que o anterior tenha sido rolado.
    effect(() => {
      this.index();
      const el = this.stage()?.nativeElement;
      if (el) el.scrollTop = 0;
    });
    inject(PlatformApi).plans().subscribe({ next: d => this.catalog.set(d.catalog), error: () => undefined });
  }

  @HostListener('document:keydown', ['$event'])
  protected onKey(e: KeyboardEvent): void {
    if (['ArrowRight', 'PageDown', ' ', 'Enter'].includes(e.key)) { e.preventDefault(); this.next(); }
    else if (['ArrowLeft', 'PageUp', 'Backspace'].includes(e.key)) { e.preventDefault(); this.prev(); }
    else if (e.key === 'Home') this.index.set(0);
    else if (e.key === 'End') this.index.set(this.slides.length - 1);
    else if (e.key === 'Escape' && !document.fullscreenElement) this.close();
    else if (e.key.toLowerCase() === 'f') this.toggleFullscreen();
  }

  protected next(): void {
    this.index.update(i => Math.min(this.slides.length - 1, i + 1));
  }

  protected prev(): void {
    this.index.update(i => Math.max(0, i - 1));
  }

  protected go(i: number): void {
    this.index.set(i);
  }

  protected toggleFullscreen(): void {
    if (document.fullscreenElement) void document.exitFullscreen();
    else void document.documentElement.requestFullscreen?.();
  }

  protected close(): void {
    if (document.fullscreenElement) void document.exitFullscreen();
    void this.router.navigate(['/vitta/propostas']);
  }

  protected sendProposal(): void {
    if (document.fullscreenElement) void document.exitFullscreen();
    void this.router.navigate(['/vitta/propostas/nova']);
  }
}
