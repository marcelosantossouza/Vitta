import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { AuthService, InsurerDto, InsurersApi, PlatformApi, problemMessage } from '@vitta/core';
import { EmptyState } from '../../shared/empty-state';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast.service';

@Component({
  selector: 'vt-insurers',
  imports: [ReactiveFormsModule, Icon, EmptyState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page">
      <div class="page-header">
        <div>
          <h1>Seguradoras</h1>
          <p class="subtitle">
            @if (canAdd()) { Catálogo de seguradoras disponível para todas as corretoras. }
            @else { Companhias disponíveis na Vitta. Falta alguma? Peça para a equipe da Vitta cadastrar. }
          </p>
        </div>
      </div>

      <div class="layout" [class.layout--single]="!canAdd()">
        <section>
          @if (loading()) {
            <div class="grid">@for (i of [1, 2, 3]; track i) { <div class="card"><div class="skeleton" style="height: 3rem"></div></div> }</div>
          } @else if (insurers().length === 0) {
            <div class="card"><vt-empty-state icon="building" title="Nenhuma seguradora" [text]="canAdd() ? 'Cadastre ao lado as seguradoras.' : 'A equipe da Vitta ainda não cadastrou seguradoras.'" /></div>
          } @else {
            <div class="grid" [class.grid--list]="canAdd()">
              @for (insurer of insurers(); track insurer.id) {
                <div class="card insurer" [class.inactive]="insurer.isActive === false">
                  @if (insurer.logoUrl) {
                    <img class="insurer__logo" [src]="insurer.logoUrl" [alt]="'Logo ' + insurer.name" />
                  } @else {
                    <span class="insurer__code">{{ insurer.code.slice(0, 3) }}</span>
                  }
                  <div class="insurer__text">
                    @if (editing() === insurer.id) {
                      <input [value]="editName()" (input)="editName.set($any($event.target).value)" maxlength="120" aria-label="Nome da seguradora" />
                    } @else {
                      <strong>{{ insurer.name }}</strong>
                    }
                    <span class="muted small mono">{{ insurer.code }}@if (insurer.isActive === false) { · inativa }</span>
                  </div>
                  @if (canAdd()) {
                    <div class="insurer__actions">
                      @if (editing() === insurer.id) {
                        <button class="btn btn--sm btn--primary" type="button" (click)="saveName(insurer)">Salvar</button>
                        <button class="btn btn--sm btn--ghost" type="button" (click)="editing.set(null)">Cancelar</button>
                      } @else {
                        <button class="btn btn--ghost btn--icon" type="button" title="Renomear" aria-label="Renomear" (click)="startEdit(insurer)"><vt-icon name="edit" [size]="15" /></button>
                        <label class="btn btn--ghost btn--icon" title="Enviar logo (PNG, JPG, WEBP ou SVG, até 300 KB)" aria-label="Enviar logo">
                          <vt-icon name="image" [size]="15" />
                          <input type="file" accept="image/png,image/jpeg,image/webp,image/svg+xml" hidden (change)="uploadLogo(insurer, $event)" />
                        </label>
                        @if (insurer.logoUrl) {
                          <button class="btn btn--ghost btn--icon" type="button" title="Remover logo" aria-label="Remover logo" (click)="removeLogo(insurer)"><vt-icon name="trash" [size]="15" /></button>
                        }
                        <button class="btn btn--sm btn--ghost" type="button" (click)="toggle(insurer)">{{ insurer.isActive === false ? 'Ativar' : 'Desativar' }}</button>
                      }
                    </div>
                  }
                </div>
              }
            </div>
          }
        </section>

        @if (canAdd()) {
        <form class="card add" [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <h2>Adicionar seguradora</h2>
          <label class="field">
            Código *
            <input formControlName="code" placeholder="Ex.: MAG" maxlength="20" />
            <span class="hint">Sigla curta usada nas importações.</span>
          </label>
          <label class="field">
            Nome *
            <input formControlName="name" placeholder="Ex.: MAG Seguros" maxlength="120" />
          </label>
          @if (error(); as message) {
            <div class="alert alert--danger"><vt-icon name="alert" [size]="18" /><span>{{ message }}</span></div>
          }
          <button class="btn btn--primary" type="submit" [disabled]="saving()"><vt-icon name="plus" [size]="18" /> Adicionar</button>
        </form>
        }
      </div>
    </div>
  `,
  styles: `
    .layout { display: grid; gap: 1rem; grid-template-columns: minmax(0, 1fr) 320px; align-items: start; }
    .layout--single { grid-template-columns: 1fr; }
    .add { display: flex; flex-direction: column; gap: 1rem; position: sticky; top: 1rem; }
    .grid--list { grid-template-columns: 1fr; }
    .insurer { display: flex; align-items: center; gap: 0.9rem; flex-wrap: wrap;
      &.inactive { opacity: 0.6; } }
    .insurer__text { display: flex; flex-direction: column; min-width: 0; flex: 1; input { min-height: 2rem; } }
    .insurer__actions { display: flex; gap: 0.2rem; align-items: center; flex-wrap: wrap; label { cursor: pointer; } }
    .insurer__logo { width: 46px; height: 46px; object-fit: contain; border-radius: 10px; background: #fff; border: 1px solid var(--vt-border); flex-shrink: 0; }
    .insurer__code {
      display: grid; place-items: center; width: 46px; height: 46px; border-radius: 12px; flex-shrink: 0;
      background: var(--vt-primary-soft); color: var(--vt-primary); font-weight: 800; font-size: max(0.8rem, var(--vt-fmin));
    }
    @media (max-width: 900px) { .layout { grid-template-columns: 1fr; } .add { position: static; } }
  `,
})
export class Insurers {
  private readonly api = inject(InsurersApi);
  private readonly toast = inject(ToastService);
  /** Catalogo unico para todas as corretoras: so a equipe da Vitta cadastra (a API tambem exige). */
  protected readonly canAdd = inject(AuthService).isSuperAdmin;

  private readonly platform = inject(PlatformApi);
  protected readonly insurers = signal<InsurerDto[]>([]);
  protected readonly editing = signal<string | null>(null);
  protected readonly editName = signal('');
  protected readonly loading = signal(true);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly form = inject(NonNullableFormBuilder).group({
    code: ['', [Validators.required, Validators.maxLength(20)]],
    name: ['', [Validators.required, Validators.maxLength(120)]],
  });

  constructor() {
    this.load();
  }

  private load(): void {
    // A equipe da Vitta ve tambem as inativas (e edita); as corretoras so as ativas.
    (this.canAdd() ? this.platform.insurers() : this.api.list()).subscribe({
      next: list => {
        this.insurers.set(list);
        this.loading.set(false);
      },
      error: err => {
        this.loading.set(false);
        this.toast.error(err, 'Não foi possível carregar as seguradoras.');
      },
    });
  }

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    this.saving.set(true);
    this.error.set(null);
    this.api.create({ code: v.code.trim().toUpperCase(), name: v.name.trim() }).subscribe({
      next: () => {
        this.toast.success('Seguradora adicionada.');
        this.form.reset();
        this.saving.set(false);
        this.load();
      },
      error: err => {
        this.saving.set(false);
        this.error.set(problemMessage(err, 'Erro ao adicionar seguradora.'));
      },
    });
  }

  protected startEdit(i: InsurerDto): void {
    this.editName.set(i.name);
    this.editing.set(i.id);
  }

  protected saveName(i: InsurerDto): void {
    this.platform.updateInsurer(i.id, { name: this.editName().trim(), isActive: i.isActive !== false }).subscribe({
      next: () => { this.editing.set(null); this.toast.success('Seguradora atualizada.'); this.load(); },
      error: err => this.toast.error(err, 'Não foi possível salvar.'),
    });
  }

  protected toggle(i: InsurerDto): void {
    const active = i.isActive === false;
    if (!active && !confirm(`Desativar ${i.name}? Ela some das listas das corretoras (as importações antigas continuam).`)) return;
    this.platform.updateInsurer(i.id, { name: i.name, isActive: active }).subscribe({
      next: () => { this.toast.success(active ? 'Seguradora ativada.' : 'Seguradora desativada.'); this.load(); },
      error: err => this.toast.error(err, 'Não foi possível alterar.'),
    });
  }

  protected uploadLogo(i: InsurerDto, event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    if (file.size > 300 * 1024) {
      this.toast.error('O logo pode ter no máximo 300 KB.');
      return;
    }
    this.platform.uploadInsurerLogo(i.id, file).subscribe({
      next: () => { this.toast.success('Logo enviado.'); this.load(); },
      error: err => this.toast.error(err, 'Não foi possível enviar o logo.'),
    });
  }

  protected removeLogo(i: InsurerDto): void {
    if (!confirm(`Remover o logo de ${i.name}?`)) return;
    this.platform.deleteInsurerLogo(i.id).subscribe({
      next: () => { this.toast.success('Logo removido.'); this.load(); },
      error: err => this.toast.error(err, 'Não foi possível remover.'),
    });
  }
}
