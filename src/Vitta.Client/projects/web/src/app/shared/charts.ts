import {
  afterNextRender, ChangeDetectionStrategy, Component, computed, DestroyRef, ElementRef, inject, input, signal,
} from '@angular/core';

/*
 * Gráficos leves em SVG (sem biblioteca): linha, colunas empilhadas e barras horizontais.
 * Regras visuais: linhas de 2px, colunas de até 24px com ponta arredondada, grade em hairline, rótulos com cor de texto
 * (nunca a cor da série), tooltip no hover/foco e legenda quando há 2+ séries.
 */

/** Cores categóricas em ordem fixa (validadas para daltonismo). A cor segue a série, nunca a posição. */
export const SERIES_COLORS = ['#257de0', '#f47230', '#00b894', '#f2a600'] as const;

const GRID = '#e7e7e7';
const AXIS = '#c2c2c2';

/** Largura do container (o SVG é redesenhado no tamanho real: texto nunca encolhe no celular). */
function useWidth(initial = 600) {
  const host = inject(ElementRef<HTMLElement>);
  const width = signal(initial);
  const destroy = inject(DestroyRef);
  afterNextRender(() => {
    const el = host.nativeElement as HTMLElement;
    width.set(Math.max(240, el.clientWidth || initial));
    if (typeof ResizeObserver === 'undefined') return;
    const ro = new ResizeObserver(entries => width.set(Math.max(240, Math.round(entries[0].contentRect.width))));
    ro.observe(el);
    destroy.onDestroy(() => ro.disconnect());
  });
  return width;
}

/**
 * Deslocamento da dica: centrada no meio do grafico e encostada para dentro nas pontas. Assim ela nunca passa da borda
 * (no celular, isso deixava a pagina inteira mais larga que a tela).
 */
export function tipShift(x: number, width: number): string {
  const share = Math.min(1, Math.max(0, x / (width || 1)));
  return `${-Math.round(share * 100)}%`;
}

/** Marcas "redondas" para o eixo (0, 500, 1.000...). */
export function niceTicks(min: number, max: number, count = 4): number[] {
  if (!isFinite(min) || !isFinite(max)) return [0];
  if (min === max) {
    max = max === 0 ? 1 : max * 1.1;
    min = Math.min(0, min);
  }
  const raw = (max - min) / count;
  const mag = Math.pow(10, Math.floor(Math.log10(raw)));
  const step = [1, 2, 5, 10].map(m => m * mag).find(s => s >= raw) ?? raw;
  const start = Math.floor(min / step) * step;
  const ticks: number[] = [];
  for (let v = start; v <= max + step * 0.001; v += step) ticks.push(Math.round(v * 100) / 100);
  if (ticks[ticks.length - 1] < max) ticks.push(ticks[ticks.length - 1] + step);
  return ticks;
}

/** Espaco (px) do valor escrito ao lado do ultimo ponto. */
const fmtEnd = (text: string) => text.length * 7.2 + 12;

export interface LinePoint {
  label: string;
  value: number;
}

/** Linha de uma série com área suave, ponto final rotulado e crosshair com tooltip. */
@Component({
  selector: 'vt-line-chart',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'vt-chart' },
  template: `
    @if (geo(); as g) {
      <svg [attr.width]="width()" [attr.height]="height()" role="img" [attr.aria-label]="label()"
        (pointermove)="move($event)" (pointerleave)="hover.set(null)">
        @for (t of g.ticks; track t.value) {
          <line [attr.x1]="g.left" [attr.x2]="g.right" [attr.y1]="t.y" [attr.y2]="t.y" [attr.stroke]="grid" stroke-width="1" />
          <text [attr.x]="g.left - 8" [attr.y]="t.y + 4" text-anchor="end" class="tick">{{ t.text }}</text>
        }
        @for (p of g.points; track $index) {
          @if (g.showX[$index]) { <text [attr.x]="p.x" [attr.y]="height() - 8" text-anchor="middle" class="tick">{{ p.label }}</text> }
        }
        <path [attr.d]="g.area" [attr.fill]="color()" fill-opacity="0.1" />
        <path [attr.d]="g.line" fill="none" [attr.stroke]="color()" stroke-width="2" stroke-linejoin="round" stroke-linecap="round" />
        @if (hover() !== null) {
          @let i = hover()!;
          <line [attr.x1]="g.points[i].x" [attr.x2]="g.points[i].x" [attr.y1]="g.top" [attr.y2]="g.bottom" [attr.stroke]="axis" stroke-width="1" />
          <circle [attr.cx]="g.points[i].x" [attr.cy]="g.points[i].y" r="5" [attr.fill]="color()" stroke="#fff" stroke-width="2" />
        }
        <circle [attr.cx]="g.last.x" [attr.cy]="g.last.y" r="4.5" [attr.fill]="color()" stroke="#fff" stroke-width="2" />
        <text [attr.x]="g.endX" [attr.y]="g.endY" [attr.text-anchor]="g.narrow ? 'end' : 'start'" class="end">{{ format()(g.last.value) }}</text>
      </svg>
      @if (hover() !== null) {
          @let i = hover()!;
        <div class="tip" [style.left.px]="g.points[i].x" [style.top.px]="g.top" [style.--shift]="tipShift(g.points[i].x, width())">
          <strong>{{ format()(g.points[i].value) }}</strong>
          <span><i [style.background]="color()"></i>{{ g.points[i].label }} · {{ seriesName() }}</span>
        </div>
      }
    }
  `,
  styles: `
    :host { display: block; position: relative; width: 100%; min-width: 0; contain: inline-size; }
    svg { display: block; overflow: visible; touch-action: pan-y; }
    .tick { font-size: 11px; fill: #666; font-variant-numeric: tabular-nums; }
    .end { font-size: 12px; font-weight: 650; fill: #191919; stroke: #fff; stroke-width: 3px; paint-order: stroke; }
    .tip { position: absolute; transform: translate(var(--shift), -105%); pointer-events: none; background: #fff; border: 1px solid rgba(11,11,11,.1);
      box-shadow: 0 4px 14px rgba(0,0,0,.08); border-radius: 8px; padding: 0.35rem 0.55rem; font-size: max(0.8rem, var(--vt-fmin)); white-space: nowrap;
      display: grid; gap: 0.1rem; z-index: 2; }
    .tip span { color: #666; display: flex; align-items: center; gap: 0.35rem; }
    .tip i { display: inline-block; width: 12px; height: 2px; border-radius: 2px; }
  `,
})
export class LineChart {
  readonly points = input.required<LinePoint[]>();
  readonly format = input<(v: number) => string>(v => String(v));
  readonly axisFormat = input<((v: number) => string) | null>(null);
  readonly color = input<string>(SERIES_COLORS[0]);
  readonly seriesName = input('');
  readonly label = input('Gráfico de linha');
  readonly height = input(220);

  protected readonly width = useWidth();
  protected readonly tipShift = tipShift;
  protected readonly hover = signal<number | null>(null);
  protected readonly grid = GRID;
  protected readonly axis = AXIS;

  protected readonly geo = computed(() => {
    const pts = this.points();
    if (!pts.length) return null;
    const w = this.width();
    const h = this.height();
    const fmt = this.axisFormat() ?? this.format();
    const values = pts.map(p => p.value);
    const lo = Math.min(...values);
    const hi = Math.max(...values);
    const pad = (hi - lo) * 0.15 || Math.abs(hi) * 0.1 || 1;
    const ticks = niceTicks(Math.max(0, lo - pad), hi + pad, 3);
    const min = ticks[0];
    const max = ticks[ticks.length - 1];
    const left = 64;
    // Grafico estreito (celular): o valor final fica acima do ponto; ao lado ele passaria da borda do cartao.
    const narrow = w < 480;
    const right = narrow ? w - 18 : w - Math.max(76, fmtEnd(this.format()(values[values.length - 1])));
    const top = narrow ? 26 : 12;
    const bottom = h - 28;
    const x = (i: number) => (pts.length === 1 ? (left + right) / 2 : left + (i * (right - left)) / (pts.length - 1));
    const y = (v: number) => bottom - ((v - min) / (max - min || 1)) * (bottom - top);
    const points = pts.map((p, i) => ({ ...p, x: x(i), y: y(p.value) }));
    const line = points.map((p, i) => `${i ? 'L' : 'M'}${p.x},${p.y}`).join(' ');
    const area = `${line} L${points[points.length - 1].x},${bottom} L${points[0].x},${bottom} Z`;
    // Rótulos do eixo X: no máximo ~1 a cada 56px.
    const every = Math.max(1, Math.ceil(pts.length / Math.max(1, Math.floor((right - left) / 56))));
    const showX = points.map((_, i) => (points.length - 1 - i) % every === 0); // ancorado no último mês
    const last = points[points.length - 1];
    return {
      left, right, top, bottom, points, line, area, showX, last, narrow,
      endX: narrow ? last.x + 14 : last.x + 8, endY: narrow ? last.y - 11 : last.y + 4,
      ticks: ticks.map(t => ({ value: t, y: y(t), text: fmt(t) })),
    };
  });

  protected move(e: PointerEvent): void {
    const g = this.geo();
    if (!g) return;
    const rect = (e.currentTarget as SVGElement).getBoundingClientRect();
    const px = e.clientX - rect.left;
    let best = 0;
    g.points.forEach((p, i) => { if (Math.abs(p.x - px) < Math.abs(g.points[best].x - px)) best = i; });
    this.hover.set(best);
  }
}

export interface ColumnSeries {
  key: string;
  label: string;
  color: string;
  values: number[];
  /** Empilha para baixo da linha de base (ex.: saídas). */
  negative?: boolean;
}

/** Colunas por mês; várias séries empilham (as negativas para baixo). Tooltip por mês com todas as séries. */
@Component({
  selector: 'vt-column-chart',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'vt-chart' },
  template: `
    @if (series().length > 1) {
      <ul class="legend">
        @for (s of series(); track s.key) { <li><i [style.background]="s.color"></i>{{ s.label }}</li> }
      </ul>
    }
    @if (geo(); as g) {
      <svg [attr.width]="width()" [attr.height]="height()" role="img" [attr.aria-label]="label()" (pointerleave)="hover.set(null)">
        @for (t of g.ticks; track t.value) {
          <line [attr.x1]="g.left" [attr.x2]="g.right" [attr.y1]="t.y" [attr.y2]="t.y" [attr.stroke]="t.value === 0 ? axis : grid" stroke-width="1" />
          <text [attr.x]="g.left - 8" [attr.y]="t.y + 4" text-anchor="end" class="tick">{{ t.text }}</text>
        }
        @for (c of g.columns; track $index; let ci = $index) {
          <g>
            @for (seg of c.segments; track seg.key) {
              <path [attr.d]="seg.d" [attr.fill]="seg.color" [attr.opacity]="hover() === null || hover() === ci ? 1 : 0.55" />
            }
            @if (c.showLabel) { <text [attr.x]="c.x" [attr.y]="c.labelY" text-anchor="middle" class="cap">{{ c.labelText }}</text> }
            @if (c.showX) { <text [attr.x]="c.x" [attr.y]="height() - 8" text-anchor="middle" class="tick">{{ c.label }}</text> }
            <rect [attr.x]="c.x - g.band / 2" [attr.y]="g.top" [attr.width]="g.band" [attr.height]="g.bottom - g.top" fill="transparent"
              tabindex="0" [attr.aria-label]="c.aria" (pointerenter)="hover.set(ci)" (focus)="hover.set(ci)" (blur)="hover.set(null)" />
          </g>
        }
      </svg>
      @if (hover() !== null) {
          @let i = hover()!;
        <div class="tip" [style.left.px]="g.columns[i].x" [style.top.px]="g.top" [style.--shift]="tipShift(g.columns[i].x, width())">
          <span class="tip__title">{{ g.columns[i].label }}</span>
          @for (s of series(); track s.key) {
            <span class="tip__row"><i [style.background]="s.color"></i><strong>{{ format()(s.values[i]) }}</strong> {{ s.label }}</span>
          }
        </div>
      }
    }
  `,
  styles: `
    :host { display: block; position: relative; width: 100%; min-width: 0; contain: inline-size; }
    svg { display: block; overflow: visible; }
    rect:focus { outline: none; }
    .tick { font-size: 11px; fill: #666; font-variant-numeric: tabular-nums; }
    .cap { font-size: 11.5px; font-weight: 650; fill: #191919; }
    .legend { display: flex; flex-wrap: wrap; gap: 0.3rem 1rem; list-style: none; margin: 0 0 0.6rem; padding: 0; font-size: max(0.8rem, var(--vt-fmin)); color: #666; }
    .legend li { display: inline-flex; align-items: center; gap: 0.35rem; }
    .legend i { width: 10px; height: 10px; border-radius: 2px; display: inline-block; }
    .tip { position: absolute; transform: translate(var(--shift), -100%); pointer-events: none; background: #fff; border: 1px solid rgba(11,11,11,.1);
      box-shadow: 0 4px 14px rgba(0,0,0,.08); border-radius: 8px; padding: 0.4rem 0.6rem; font-size: max(0.8rem, var(--vt-fmin)); white-space: nowrap;
      display: grid; gap: 0.15rem; z-index: 2; }
    .tip__title { color: #666; }
    .tip__row { display: flex; align-items: center; gap: 0.35rem; color: #666; }
    .tip__row strong { color: #191919; }
    .tip i { display: inline-block; width: 12px; height: 2px; border-radius: 2px; }
  `,
})
export class ColumnChart {
  readonly labels = input.required<string[]>();
  readonly series = input.required<ColumnSeries[]>();
  readonly format = input<(v: number) => string>(v => String(v));
  readonly axisFormat = input<((v: number) => string) | null>(null);
  readonly label = input('Gráfico de colunas');
  readonly height = input(220);
  /** Rótulo no topo só da última coluna (série única). */
  readonly labelLast = input(true);

  protected readonly width = useWidth();
  protected readonly tipShift = tipShift;
  protected readonly hover = signal<number | null>(null);
  protected readonly grid = GRID;
  protected readonly axis = AXIS;

  protected readonly geo = computed(() => {
    const labels = this.labels();
    const series = this.series();
    if (!labels.length) return null;
    const w = this.width();
    const h = this.height();
    const fmt = this.axisFormat() ?? this.format();
    const up = labels.map((_, i) => series.filter(s => !s.negative).reduce((a, s) => a + Math.max(0, s.values[i] ?? 0), 0));
    const down = labels.map((_, i) => series.filter(s => s.negative).reduce((a, s) => a + Math.max(0, s.values[i] ?? 0), 0));
    const ticks = niceTicks(-Math.max(0, ...down), Math.max(0, ...up) || 1, 4);
    const min = ticks[0];
    const max = ticks[ticks.length - 1];
    const left = 56;
    const right = w - 8;
    const top = 18;
    const bottom = h - 28;
    const y = (v: number) => bottom - ((v - min) / (max - min || 1)) * (bottom - top);
    const band = (right - left) / labels.length;
    const bar = Math.min(24, band * 0.6);
    const GAP = 2;
    const r = 4;
    const every = Math.max(1, Math.ceil(labels.length / Math.max(1, Math.floor((right - left) / 48))));
    const single = series.length === 1;

    const columns = labels.map((label, i) => {
      const x = left + band * i + band / 2;
      const segments: { key: string; color: string; d: string }[] = [];
      for (const dir of [1, -1]) {
        const list = series.filter(s => (dir === 1 ? !s.negative : s.negative)).filter(s => (s.values[i] ?? 0) > 0);
        let acc = 0;
        list.forEach((s, k) => {
          const v = s.values[i];
          const y0 = y(dir * acc);
          const y1 = y(dir * (acc + v));
          acc += v;
          const isEnd = k === list.length - 1;
          // Espaço de 2px entre segmentos; ponta arredondada só na extremidade, reta na base.
          const a = dir === 1 ? y1 + (isEnd ? 0 : GAP / 2) : y0 + (k === 0 ? 0 : GAP / 2);
          const b = dir === 1 ? y0 - (k === 0 ? 0 : GAP / 2) : y1 - (isEnd ? 0 : GAP / 2);
          if (b - a < 0.5) return;
          const rr = isEnd ? Math.min(r, (b - a) / 2, bar / 2) : 0;
          const l = x - bar / 2;
          const rt = x + bar / 2;
          const d = dir === 1
            ? `M${l},${b} L${l},${a + rr} Q${l},${a} ${l + rr},${a} L${rt - rr},${a} Q${rt},${a} ${rt},${a + rr} L${rt},${b} Z`
            : `M${l},${a} L${l},${b - rr} Q${l},${b} ${l + rr},${b} L${rt - rr},${b} Q${rt},${b} ${rt},${b - rr} L${rt},${a} Z`;
          segments.push({ key: s.key, color: s.color, d });
        });
      }
      const total = up[i];
      return {
        x, label, segments,
        showX: (labels.length - 1 - i) % every === 0,
        showLabel: single && this.labelLast() && i === labels.length - 1 && total > 0,
        labelY: y(total) - 6,
        labelText: this.format()(total),
        aria: `${label}: ${series.map(s => `${s.label} ${this.format()(s.values[i] ?? 0)}`).join(', ')}`,
      };
    });
    return { left, right, top, bottom, band, columns, ticks: ticks.map(t => ({ value: t, y: y(t), text: fmt(Math.abs(t)) })) };
  });
}

export interface BarRow {
  label: string;
  value: number;
  /** Texto na ponta da barra (um número só). */
  valueText: string;
  color?: string;
  /** Linha secundária no tooltip/leitor de tela. */
  note?: string;
}

/** Barras horizontais com o valor na ponta (divisão por seguradora/produto, saídas por categoria). */
@Component({
  selector: 'vt-bar-list',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ul>
      @for (r of rows(); track r.label) {
        <li [attr.title]="r.note ?? null">
          <span class="label">{{ r.label }}</span>
          <span class="track"><span class="bar" [style.width.%]="pct(r.value)" [style.background]="r.color ?? defaultColor"></span></span>
          <span class="value">{{ r.valueText }}</span>
        </li>
      }
    </ul>
  `,
  styles: `
    ul { list-style: none; margin: 0; padding: 0; display: grid; gap: 0.55rem; }
    li { display: grid; grid-template-columns: minmax(0, 11rem) 1fr auto; gap: 0.6rem; align-items: center; font-size: max(0.85rem, var(--vt-fmin)); }
    .label { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .track { height: 14px; display: block; }
    .bar { display: block; height: 100%; min-width: 3px; border-radius: 0 4px 4px 0; }
    .value { font-variant-numeric: tabular-nums; font-weight: 600; white-space: nowrap; }
    @media (max-width: 520px) { li { grid-template-columns: minmax(0, 7.5rem) 1fr auto; } }
  `,
})
export class BarList {
  readonly rows = input.required<BarRow[]>();
  protected readonly defaultColor = SERIES_COLORS[0];
  private readonly max = computed(() => Math.max(0, ...this.rows().map(r => r.value)));
  protected pct(v: number): number {
    const m = this.max();
    return m > 0 ? Math.max(0, (v / m) * 100) : 0;
  }
}
