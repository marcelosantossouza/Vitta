import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { BrandColorOption, contrastWithWhite, DEFAULT_BRAND_SUGGESTIONS, looksLikeVitta } from '@vitta/core';
import { Icon } from './icon';

/**
 * Escolha da cor da marca da corretora: sugestoes que nao se confundem com o verde do Vitta, cor livre,
 * checagem de contraste do texto branco e previa do topo do menu, de um botao e do site.
 */
@Component({
  selector: 'vt-brand-picker',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="swatches" role="radiogroup" aria-label="Cores sugeridas">
      @for (s of suggestions(); track s.hex) {
        <button type="button" class="swatch" role="radio" [attr.aria-checked]="value() === s.hex" [class.on]="value() === s.hex"
          [style.background]="s.hex" [title]="s.name" [attr.aria-label]="s.name" (click)="colorChange.emit(s.hex)">
          @if (value() === s.hex) { <vt-icon name="check" [size]="16" /> }
        </button>
      }
      <label class="custom" title="Outra cor">
        <input type="color" [value]="value()" (input)="colorChange.emit($any($event.target).value.toLowerCase())" aria-label="Outra cor" />
        <span class="mono small">{{ value() }}</span>
      </label>
    </div>

    <div class="checks">
      @if (contrast() >= good) {
        <span class="badge badge--success"><vt-icon name="check" [size]="12" /> Texto bem legível ({{ contrast().toFixed(1) }}:1)</span>
      } @else if (contrast() >= min) {
        <span class="badge badge--warning">Legível em botões e títulos ({{ contrast().toFixed(1) }}:1). Um tom mais escuro fica melhor.</span>
      } @else {
        <span class="badge badge--danger">Clara demais: o texto branco fica ilegível ({{ contrast().toFixed(1) }}:1)</span>
      }
      @if (likeVitta()) {
        <span class="badge badge--warning">Parecida com o verde do Vitta: sua corretora pode parecer o Vitta.</span>
      }
    </div>

    <div class="preview" [style.--brand]="value()" aria-label="Prévia">
      <div class="pv-menu">
        <span class="pv-vitta">Vitta</span>
        <span class="pv-chip">
          @if (logoUrl(); as logo) { <img [src]="logo" alt="" /> } @else { <vt-icon name="building" [size]="13" /> }
          {{ name() || 'Sua corretora' }}
        </span>
      </div>
      <div class="pv-site">
        <div class="pv-hero">
          @if (logoUrl(); as logo) { <img [src]="logo" alt="" /> }
          <strong>{{ name() || 'Sua corretora' }}</strong>
          <small>Seguro de vida com quem entende</small>
        </div>
        <span class="pv-btn">Falar no WhatsApp</span>
      </div>
    </div>
  `,
  styles: `
    :host { display: grid; gap: 0.75rem; }
    .swatches { display: flex; flex-wrap: wrap; gap: 0.5rem; align-items: center; }
    .swatch {
      width: 36px; height: 36px; border-radius: 10px; border: 2px solid transparent; cursor: pointer; color: #fff;
      display: grid; place-items: center; box-shadow: inset 0 0 0 1px rgba(0, 0, 0, 0.08);
      &.on { border-color: var(--vt-text); }
    }
    .custom { display: inline-flex; align-items: center; gap: 0.4rem; padding: 0.2rem 0.5rem; border: 1px solid var(--vt-border);
      border-radius: 10px; cursor: pointer; color: var(--vt-text);
      input { width: 28px; height: 28px; min-height: 0; padding: 0; border: 0; background: none; cursor: pointer; } }
    .checks { display: flex; flex-wrap: wrap; gap: 0.4rem; .badge { white-space: normal; } }
    .preview { display: grid; grid-template-columns: minmax(140px, 0.8fr) 2fr; border: 1px solid var(--vt-border); border-radius: var(--vt-radius-sm); overflow: hidden; }
    .pv-menu { background: var(--vt-surface-dark); padding: 0.8rem; display: grid; gap: 0.6rem; align-content: start; }
    .pv-vitta { color: #fff; font-weight: 800; font-size: 0.95rem; }
    .pv-chip { display: flex; align-items: center; gap: 0.35rem; background: var(--brand); color: #fff; border-radius: 8px;
      padding: 0.35rem 0.5rem; font-size: max(0.72rem, var(--vt-fmin)); font-weight: 650; overflow: hidden; white-space: nowrap;
      img { width: 16px; height: 16px; object-fit: contain; background: #fff; border-radius: 4px; } }
    .pv-site { display: grid; gap: 0.6rem; padding: 0.8rem; background: var(--vt-surface); align-content: start; }
    .pv-hero { background: var(--brand); color: #fff; border-radius: 8px; padding: 0.7rem; display: grid; gap: 0.15rem;
      img { width: 28px; height: 28px; object-fit: contain; background: #fff; border-radius: 6px; padding: 2px; }
      strong { font-size: max(0.9rem, var(--vt-fmin)); } small { opacity: 0.85; font-size: max(0.72rem, var(--vt-fmin)); } }
    .pv-btn { justify-self: start; background: var(--brand); color: #fff; border-radius: 8px; padding: 0.35rem 0.7rem; font-size: max(0.75rem, var(--vt-fmin)); font-weight: 650; }
    @media (max-width: 480px) { .preview { grid-template-columns: 1fr; } }
  `,
})
export class BrandPicker {
  readonly value = input.required<string>();
  readonly suggestions = input<BrandColorOption[]>(DEFAULT_BRAND_SUGGESTIONS);
  readonly name = input<string | null>(null);
  readonly logoUrl = input<string | null>(null);
  readonly colorChange = output<string>();

  protected readonly min = 3;
  protected readonly good = 4.5;
  protected readonly contrast = computed(() => contrastWithWhite(this.value()));
  protected readonly likeVitta = computed(() => looksLikeVitta(this.value()));

  /** A cor pode ser salva (a API recusa abaixo do minimo). */
  static readable(hex: string): boolean {
    return contrastWithWhite(hex) >= 3;
  }
}
