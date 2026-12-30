import { ChangeDetectionStrategy, Component, computed, inject, input, OnInit, output, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { toSignal } from '@angular/core/rxjs-interop';
import {
  OCCURRENCE_CATEGORY_LABELS, OCCURRENCE_IMPACT_LABELS, OccurrenceCategory, OccurrenceImpact, OccurrenceInput, OccurrencesApi,
  OccurrenceSummaryDto, occurrenceFixedImpact, PolicyDto, PortfolioChangeDto, PortfolioOccurrenceDto, problemMessage, todayIso,
} from '@vitta/core';
import { Observable } from 'rxjs';
import { Icon } from '../../shared/icon';
import { Sheet } from '../../shared/sheet';

/** De onde vem a ocorrência: a saída da importação (depois) ou o cliente (antes de importar). */
export type OccurrenceTarget =
  | { kind: 'change'; change: PortfolioChangeDto }
  | { kind: 'client'; clientId: string; clientName: string; policies: PolicyDto[] };

const CATEGORIES = Object.keys(OCCURRENCE_CATEGORY_LABELS) as OccurrenceCategory[];

/** "yyyy-MM-dd" -> "yyyy-MM" (input type=month) e de volta para o 1º dia. */
const toMonthInput = (iso: string | null | undefined) => (iso ? iso.slice(0, 7) : '');
const fromMonthInput = (value: string) => (value ? `${value}-01` : null);
function addMonth(month: string): string {
  const [y, m] = month.split('-').map(Number);
  return m === 12 ? `${y + 1}-01` : `${y}-${String(m + 1).padStart(2, '0')}`;
}

/** Marcar ou editar a ocorrência de uma saída/mudança (categoria, perda ou adiamento, volta prevista). */
@Component({
  selector: 'vt-occurrence-dialog',
  imports: [ReactiveFormsModule, DatePipe, Icon, Sheet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <vt-sheet [title]="existing() ? 'Editar ocorrência' : 'Explicar saída ou mudança'" (closed)="closed.emit()">
      <p class="who">
        <strong>{{ holderName() }}</strong>
        @if (policyLabel(); as p) { <span class="muted"> · {{ p }}</span> }
      </p>
      <form [formGroup]="form" (ngSubmit)="save()" novalidate>
        <div class="form-grid">
          @if (target().kind === 'client' && !existing()) {
            <label class="field span-all">
              Apólice
              <select formControlName="policyId">
                <option value="">Cliente todo (sem apólice específica)</option>
                @for (p of clientPolicies(); track p.id) {
                  <option [value]="p.id">{{ p.policyNumber }} · {{ p.insurerName }} · {{ p.productName }}</option>
                }
              </select>
            </label>
          }
          <label class="field span-all">
            O que aconteceu? *
            <select formControlName="category">
              @for (c of categories; track c) { <option [value]="c">{{ categoryLabels[c] }}</option> }
            </select>
          </label>

          @if (fixedImpact(); as fixed) {
            <div class="span-all impact" [class.impact--deferral]="fixed === 'Deferral'">
              <vt-icon [name]="fixed === 'Deferral' ? 'clock' : 'trending-down'" [size]="18" />
              @if (fixed === 'Deferral') {
                <span><strong>Adiamento</strong>: a receita volta depois (ex.: apólice nova no mês seguinte). Não conta como perda.</span>
              } @else {
                <span><strong>Perda</strong>: a receita deste cliente sai da carteira.</span>
              }
            </div>
          } @else {
            <fieldset class="field span-all">
              <legend>É perda ou adiamento? *</legend>
              <div class="radios">
                @for (i of impacts; track i) {
                  <label class="radio"><input type="radio" formControlName="impact" [value]="i" /> {{ impactLabels[i] }}</label>
                }
              </div>
            </fieldset>
          }

          <label class="field">
            Mês da saída *
            <input type="month" formControlName="referenceMonth" />
          </label>

          @if (impact() === 'Deferral') {
            <label class="field">
              Volta prevista
              <input type="month" formControlName="expectedReturnMonth" [min]="form.controls.referenceMonth.value" />
            </label>
            <label class="field">
              Receita esperada na volta (R$)
              <input type="number" min="0" step="0.01" inputmode="decimal" formControlName="expectedRevenue" placeholder="Ex.: 240,00" />
              <span class="hint">Sua comissão no mês da volta (a apólice nova pode pagar mais, ex.: 200%).</span>
            </label>
            <label class="field">
              Apólice nova
              @if (replacementOptions().length > 0) {
                <select formControlName="replacementPolicyId">
                  <option value="">Ainda não cadastrada</option>
                  @for (p of replacementOptions(); track p.id) { <option [value]="p.id">{{ p.policyNumber }} · {{ p.productName }}</option> }
                </select>
              }
              @if (!form.controls.replacementPolicyId.value) {
                <input formControlName="replacementPolicyNumber" placeholder="Nº da apólice nova (se já souber)" maxlength="50" />
              }
            </label>
          }

          <label class="field span-all">
            Descrição
            <textarea formControlName="description" rows="3" maxlength="1000" placeholder="Ex.: migrou do plano A para o B; nova apólice começa a pagar em janeiro"></textarea>
          </label>
        </div>

        @if (existing(); as e) {
          <p class="muted small">
            Marcada por {{ e.markedByName || 'alguém' }} em {{ e.createdAt | date: 'dd/MM/yyyy HH:mm' }}
          </p>
        }
        @if (error(); as message) {
          <div class="alert alert--danger" style="margin-top: 1rem"><vt-icon name="alert" [size]="18" /><span>{{ message }}</span></div>
        }
        <div class="form-actions">
          @if (existing() && canDelete()) {
            <button class="btn btn--ghost btn--danger-text" type="button" (click)="remove()" [disabled]="busy()"><vt-icon name="trash" [size]="16" /> Excluir</button>
          }
          <span class="spacer"></span>
          <button class="btn" type="button" (click)="closed.emit()">Cancelar</button>
          <button class="btn btn--primary" type="submit" [disabled]="busy()">{{ busy() ? 'Salvando…' : 'Salvar' }}</button>
        </div>
      </form>
    </vt-sheet>
  `,
  styles: `
    .who { margin: 0 0 1rem; }
    .impact { display: flex; gap: 0.6rem; align-items: flex-start; padding: 0.7rem 0.9rem; border-radius: 10px;
      background: var(--vt-danger-soft); font-size: max(0.9rem, var(--vt-fmin)); }
    .impact--deferral { background: var(--vt-info-soft); }
    fieldset { border: 0; padding: 0; margin: 0; }
    legend { margin-bottom: 0.4rem; }
    .radios { display: flex; gap: 1.2rem; flex-wrap: wrap; }
    .radio { display: inline-flex; gap: 0.4rem; align-items: center; font-weight: 500; }
    .form-actions { display: flex; gap: 0.5rem; align-items: center; }
    .spacer { flex: 1; }
    .btn--danger-text { color: var(--vt-danger); }
  `,
})
export class OccurrenceDialog implements OnInit {
  private readonly api = inject(OccurrencesApi);
  private readonly fb = inject(NonNullableFormBuilder);

  readonly target = input.required<OccurrenceTarget>();
  /** Ocorrência já marcada (editar). */
  readonly existing = input<OccurrenceSummaryDto | PortfolioOccurrenceDto | null>(null);
  /** Apólices do cliente para escolher a apólice nova da migração. */
  readonly policies = input<PolicyDto[]>([]);
  readonly canDelete = input(false);
  /** Apólice já escolhida (atalho na linha da apólice do cliente). */
  readonly initialPolicyId = input<string | null>(null);
  readonly saved = output<PortfolioOccurrenceDto | null>();
  readonly closed = output<void>();

  protected readonly categories = CATEGORIES;
  protected readonly categoryLabels = OCCURRENCE_CATEGORY_LABELS;
  protected readonly impacts: OccurrenceImpact[] = ['Loss', 'Deferral'];
  protected readonly impactLabels = OCCURRENCE_IMPACT_LABELS;
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly form = this.fb.group({
    policyId: [''],
    category: ['CancelledByClient' as OccurrenceCategory, Validators.required],
    impact: ['Loss' as OccurrenceImpact],
    referenceMonth: [todayIso().slice(0, 7), Validators.required],
    expectedReturnMonth: [''],
    expectedRevenue: [null as number | null, Validators.min(0)],
    replacementPolicyId: [''],
    replacementPolicyNumber: [''],
    description: ['', Validators.maxLength(1000)],
  });

  private readonly value = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });
  protected readonly fixedImpact = computed(() => occurrenceFixedImpact((this.value().category ?? 'Other') as OccurrenceCategory));
  protected readonly impact = computed(() => this.fixedImpact() ?? (this.value().impact as OccurrenceImpact) ?? 'Loss');

  protected readonly clientPolicies = computed(() => {
    const t = this.target();
    return t.kind === 'client' ? t.policies : [];
  });

  protected readonly holderName = computed(() => {
    const t = this.target();
    const e = this.existing();
    if (t.kind === 'change') return t.change.holderName;
    return e && 'holderName' in e ? e.holderName : t.clientName;
  });

  protected readonly policyLabel = computed(() => {
    const t = this.target();
    const e = this.existing();
    if (t.kind === 'change') return `${t.change.insurerName} · ${t.change.policyNumber}`;
    if (e && 'policyNumber' in e && e.policyNumber) return `${e.insurerName ?? ''} · ${e.policyNumber}`;
    return null;
  });

  /** Apólice nova: as do cliente, menos a que saiu. */
  protected readonly replacementOptions = computed(() => {
    const t = this.target();
    const all = t.kind === 'client' ? t.policies : this.policies();
    const leavingId = this.value().policyId || null;
    const leavingNumber = t.kind === 'change' ? t.change.policyNumber : null;
    return all.filter(p => p.id !== leavingId && p.policyNumber !== leavingNumber);
  });

  ngOnInit(): void {
    const e = this.existing();
    const t = this.target();
    if (e) {
      this.form.reset({
        policyId: '',
        category: e.category,
        impact: e.impact,
        referenceMonth: toMonthInput('referenceMonth' in e ? e.referenceMonth : t.kind === 'change' ? t.change.referenceMonth : todayIso()),
        expectedReturnMonth: toMonthInput(e.expectedReturnMonth),
        expectedRevenue: e.expectedRevenue,
        replacementPolicyId: 'replacementPolicyId' in e ? (e.replacementPolicyId ?? '') : '',
        replacementPolicyNumber: e.replacementPolicyNumber ?? '',
        description: e.description ?? '',
      });
    } else if (t.kind === 'change') {
      this.form.patchValue({ referenceMonth: toMonthInput(t.change.referenceMonth) });
    }
    if (!e && t.kind === 'client' && this.initialPolicyId()) {
      this.form.patchValue({ policyId: this.initialPolicyId()! });
    }

    // Adiamento: sugere a volta no mês seguinte à saída.
    this.form.controls.category.valueChanges.subscribe(() => this.suggestReturn());
    this.form.controls.impact.valueChanges.subscribe(() => this.suggestReturn());
  }

  private suggestReturn(): void {
    const v = this.form.getRawValue();
    if (this.impact() === 'Deferral' && !v.expectedReturnMonth && v.referenceMonth) {
      this.form.controls.expectedReturnMonth.setValue(addMonth(v.referenceMonth));
    }
  }

  protected save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    const deferral = this.impact() === 'Deferral';
    const revenue = v.expectedRevenue === null || (v.expectedRevenue as unknown) === '' ? null : Number(v.expectedRevenue);
    const input: OccurrenceInput = {
      category: v.category,
      impact: this.fixedImpact() ? null : v.impact,
      description: v.description.trim() || null,
      referenceMonth: fromMonthInput(v.referenceMonth),
      expectedReturnMonth: deferral ? fromMonthInput(v.expectedReturnMonth) : null,
      expectedRevenue: deferral ? revenue : null,
      replacementPolicyId: deferral ? v.replacementPolicyId || null : null,
      replacementPolicyNumber: deferral && !v.replacementPolicyId ? v.replacementPolicyNumber.trim() || null : null,
    };
    const t = this.target();
    const existing = this.existing();
    const request$: Observable<PortfolioOccurrenceDto> = existing
      ? this.api.update(existing.id, input)
      : t.kind === 'change'
        ? this.api.create({ portfolioChangeId: t.change.id, occurrence: input })
        : this.api.create({ clientId: t.clientId, policyId: v.policyId || null, occurrence: input });
    this.busy.set(true);
    this.error.set(null);
    request$.subscribe({
      next: saved => {
        this.busy.set(false);
        this.saved.emit(saved);
      },
      error: err => {
        this.busy.set(false);
        this.error.set(problemMessage(err, 'Não foi possível salvar a ocorrência.'));
      },
    });
  }

  protected remove(): void {
    const e = this.existing();
    if (!e || !confirm('Excluir esta ocorrência? A saída volta a ficar sem explicação.')) return;
    this.busy.set(true);
    this.api.delete(e.id).subscribe({
      next: () => {
        this.busy.set(false);
        this.saved.emit(null);
      },
      error: err => {
        this.busy.set(false);
        this.error.set(problemMessage(err, 'Não foi possível excluir.'));
      },
    });
  }
}
