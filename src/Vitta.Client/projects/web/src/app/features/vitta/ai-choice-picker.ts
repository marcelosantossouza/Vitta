import { ChangeDetectionStrategy, Component, computed, effect, input, output, signal, untracked } from '@angular/core';
import { AI_EFFORT_LABELS, AiChoiceDto, AiEffort, AiProviderId, AiProviderInfo, AiSettingsInput, toAiProviderEnum } from '@vitta/core';
import { Icon } from '../../shared/icon';

const CUSTOM = '__custom__';

/** Provedor, modelo e esforco da IA (padrao da Vitta ou excecao de uma corretora). */
@Component({
  selector: 'vt-ai-choice-picker',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="field">
      Provedor
      <div class="providers" role="radiogroup" aria-label="Provedor de IA">
        @for (p of providers(); track p.id) {
          <button type="button" class="provider" role="radio" [attr.aria-checked]="provider() === p.id" [class.active]="provider() === p.id"
            (click)="selectProvider(p.id)">
            <strong>{{ p.label }}</strong>
            @if (p.configured) {
              <span class="badge badge--success">Chave no .env</span>
            } @else {
              <span class="badge badge--warning">Sem chave no .env</span>
            }
          </button>
        } @empty {
          <span class="muted small">Lista de provedores indisponível com o serviço de IA fora do ar.</span>
        }
      </div>
      @if (current(); as p) {
        @if (!p.configured) {
          <span class="hint"><vt-icon name="key" [size]="13" /> Para usar {{ p.label }}, coloque
            <code>{{ p.id === 'groq' ? 'VITTA_AI_GROQ_API_KEY' : 'VITTA_AI_ANTHROPIC_API_KEY' }}</code> no .env do servidor e reinicie o serviço de IA.</span>
        }
      }
    </div>

    <label class="field">
      Modelo
      <select (change)="modelOption.set($any($event.target).value); emit()">
        @for (m of current()?.models ?? []; track m.id) {
          <option [value]="m.id" [selected]="modelOption() === m.id">{{ m.label }} ({{ m.id }})</option>
        }
        <option [value]="custom" [selected]="modelOption() === custom">Outro modelo…</option>
      </select>
      @if (modelOption() === custom) {
        <input [value]="customModel()" (input)="customModel.set($any($event.target).value); emit()" maxlength="100"
          placeholder="Id do modelo, ex.: claude-haiku-5-5" />
      }
      @if (selectedNote(); as note) { <span class="hint">{{ note }}</span> }
    </label>

    <label class="field">
      Esforço de raciocínio
      <select (change)="effort.set($any($event.target).value); emit()">
        @for (e of efforts; track e) { <option [value]="e" [selected]="effort() === e">{{ effortLabels[e] }}</option> }
      </select>
    </label>
  `,
  styles: `
    :host { display: grid; gap: 1rem; }
    .providers { display: grid; gap: 0.75rem; grid-template-columns: repeat(auto-fit, minmax(200px, 1fr)); }
    .provider {
      display: flex; flex-direction: column; align-items: flex-start; gap: 0.4rem; padding: 0.9rem 1rem; text-align: left;
      border: 1px solid var(--vt-border); border-radius: var(--vt-radius-sm); background: var(--vt-surface); color: var(--vt-text);
      cursor: pointer; font: inherit;
      &.active { border-color: var(--vt-primary); box-shadow: 0 0 0 3px var(--vt-primary-soft); }
    }
    code { font-size: max(0.85em, var(--vt-fmin)); }
  `,
})
export class AiChoicePicker {
  readonly providers = input<AiProviderInfo[]>([]);
  /** Escolha atual (nula = comeca pelo padrao do provedor). */
  readonly value = input<AiChoiceDto | null>(null);
  readonly changed = output<AiSettingsInput | null>();

  protected readonly effortLabels = AI_EFFORT_LABELS;
  protected readonly efforts: AiEffort[] = ['low', 'medium', 'high'];
  protected readonly custom = CUSTOM;

  protected readonly provider = signal<AiProviderId>('anthropic');
  protected readonly modelOption = signal('');
  protected readonly customModel = signal('');
  protected readonly effort = signal<AiEffort>('medium');

  protected readonly current = computed(() => this.providers().find(p => p.id === this.provider()));
  protected readonly selectedNote = computed(() => this.current()?.models.find(m => m.id === this.modelOption())?.note ?? null);

  constructor() {
    effect(() => {
      const v = this.value();
      const providers = this.providers();
      untracked(() => {
        const first = providers.find(p => p.configured) ?? providers[0];
        this.provider.set((v?.provider as AiProviderId) ?? first?.id ?? 'anthropic');
        this.effort.set((v?.effort as AiEffort) ?? 'medium');
        this.applyModel(v?.model ?? this.current()?.defaultModel ?? '');
        this.emit();
      });
    });
  }

  private applyModel(model: string): void {
    const known = this.current()?.models.some(m => m.id === model);
    if (known || !model) {
      this.modelOption.set(model || (this.current()?.models[0]?.id ?? ''));
      this.customModel.set('');
    } else {
      this.modelOption.set(CUSTOM);
      this.customModel.set(model);
    }
  }

  protected selectProvider(id: AiProviderId): void {
    if (this.provider() === id) return;
    this.provider.set(id);
    const p = this.current();
    this.applyModel(p?.defaultModel ?? p?.models[0]?.id ?? '');
    this.emit();
  }

  protected emit(): void {
    const model = (this.modelOption() === CUSTOM ? this.customModel() : this.modelOption()).trim();
    this.changed.emit(model ? { provider: toAiProviderEnum(this.provider()), model, effort: this.effort() } : null);
  }
}
