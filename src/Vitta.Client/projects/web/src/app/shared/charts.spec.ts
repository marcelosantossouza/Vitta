import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { compactBrl, shortMonth } from '../features/portfolio-dashboard/portfolio-dashboard';
import { BarList, BarRow, ColumnChart, ColumnSeries, LineChart, LinePoint, niceTicks, tipShift } from './charts';

@Component({
  imports: [LineChart, ColumnChart, BarList],
  template: `
    <vt-line-chart [points]="points()" />
    <vt-column-chart [labels]="labels()" [series]="series()" />
    <vt-bar-list [rows]="rows()" />
  `,
})
class Host {
  readonly points = signal<LinePoint[]>([
    { label: 'out/26', value: 100 },
    { label: 'nov/26', value: 150 },
    { label: 'dez/26', value: 120 },
  ]);
  readonly labels = signal(['nov/26', 'dez/26']);
  readonly series = signal<ColumnSeries[]>([
    { key: 'in', label: 'Entradas', color: '#257de0', values: [3, 1] },
    { key: 'loss', label: 'Perda', color: '#f47230', values: [0, 2], negative: true },
    { key: 'def', label: 'Adiamento', color: '#00b894', values: [1, 1], negative: true },
  ]);
  readonly rows = signal<BarRow[]>([
    { label: 'MAG', value: 75, valueText: '75%' },
    { label: 'Prudential', value: 25, valueText: '25%' },
  ]);
}

describe('charts', () => {
  it('niceTicks gives round steps covering the range, including negatives', () => {
    expect(niceTicks(0, 950, 4)).toEqual([0, 500, 1000]);
    expect(niceTicks(128, 141, 3)).toEqual([125, 130, 135, 140, 145]);
    const t = niceTicks(-3, 4, 4);
    expect(t[0]).toBeLessThanOrEqual(-3);
    expect(t[t.length - 1]).toBeGreaterThanOrEqual(4);
    expect(t).toContain(0);
  });

  it('formats short months and compact money for axes', () => {
    expect(shortMonth('2026-12-01')).toBe('dez/26');
    expect(compactBrl(950)).toBe('R$ 950');
    expect(compactBrl(12_500)).toBe('R$ 12,5 mil');
    expect(compactBrl(1_200_000)).toBe('R$ 1,2 mi');
  });

  it('renders line, stacked columns (exits below the baseline), legend and bars', () => {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;

    const line = el.querySelector('vt-line-chart')!;
    expect(line.querySelectorAll('path').length).toBe(2); // área + linha
    expect(line.textContent).toContain('120'); // valor do último ponto

    const columns = el.querySelector('vt-column-chart')!;
    expect(Array.from(columns.querySelectorAll('.legend li')).map(li => li.textContent?.trim())).toEqual(['Entradas', 'Perda', 'Adiamento']);
    // nov: entrada + adiamento; dez: entrada + perda + adiamento (zeros não desenham)
    expect(columns.querySelectorAll('svg path').length).toBe(5);

    const bars = el.querySelectorAll<HTMLElement>('vt-bar-list .bar');
    expect(bars.length).toBe(2);
    expect(bars[0].style.width).toBe('100%');
    expect(bars[1].style.width).toMatch(/^33\.33/);
  });

  it('shows the tooltip for the first column too (index 0)', () => {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const hit = el.querySelector('vt-column-chart rect[tabindex="0"]')!;
    hit.dispatchEvent(new Event('focus'));
    fixture.detectChanges();
    const tip = el.querySelector('vt-column-chart .tip');
    expect(tip?.textContent).toContain('nov/26');
    expect(tip?.textContent).toContain('Entradas');
  });
});

describe('tipShift', () => {
  it('mantem a dica dentro do grafico em qualquer ponto', () => {
    const [chart, tip] = [300, 160];
    for (const x of [0, 40, 150, 280, 300]) {
      const left = x + (parseFloat(tipShift(x, chart)) / 100) * tip;
      expect(left).toBeGreaterThanOrEqual(-1);
      expect(left + tip).toBeLessThanOrEqual(chart + 1);
    }
  });
});
