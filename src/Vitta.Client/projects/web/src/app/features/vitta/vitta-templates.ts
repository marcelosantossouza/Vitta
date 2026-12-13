import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { IMPORT_TEMPLATE_KIND_LABELS, ImportTemplateKind, LibraryTemplateDto, PlatformApi } from '@vitta/core';
import { EmptyState } from '../../shared/empty-state';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast.service';
import { dateTime } from './vitta-shared';

/** Biblioteca de modelos de planilha por seguradora: todas as corretoras veem, usam ou copiam. */
@Component({
  selector: 'vt-vitta-templates',
  imports: [Icon, RouterLink, EmptyState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page">
      <div class="page-header">
        <div><h1>Modelos de planilha</h1>
          <p class="subtitle">Biblioteca da Vitta: modelos prontos por seguradora. As corretoras usam direto na importação ou fazem uma cópia para ajustar.</p></div>
        <a class="btn btn--primary" routerLink="/vitta/modelos/novo"><vt-icon name="sparkles" [size]="18" /> Novo modelo</a>
      </div>

      <div class="tabs" role="tablist" aria-label="Filtrar por tipo">
        <button type="button" role="tab" [class.active]="filter() === ''" (click)="filter.set('')">Todos</button>
        @for (k of kinds; track k) { <button type="button" role="tab" [class.active]="filter() === k" (click)="filter.set(k)">{{ kindLabels[k] }}</button> }
      </div>

      <section class="card card--flush sections">
        @if (loading()) {
          <div style="padding: 1rem; display: grid; gap: 0.75rem">@for (i of [1, 2]; track i) { <div class="skeleton" style="height: 2.2rem"></div> }</div>
        } @else if (visible().length === 0) {
          <vt-empty-state icon="sheet" title="Nenhum modelo na biblioteca" text="Envie a planilha de uma seguradora e monte o modelo uma vez para todas as corretoras." />
        } @else {
          <div class="table-wrap">
            <table class="responsive">
              <thead><tr><th>Nome</th><th>Tipo</th><th>Seguradora</th><th>Atualizado</th><th>Situação</th><th></th></tr></thead>
              <tbody>
                @for (t of visible(); track t.id) {
                  <tr [class.inactive]="!t.isActive">
                    <td data-label="Nome"><a [routerLink]="['/vitta/modelos', t.id]"><strong>{{ t.name }}</strong></a>
                      @if (t.notes) { <br /><small class="muted">{{ t.notes }}</small> }</td>
                    <td data-label="Tipo"><span class="badge" [class.badge--info]="t.kind === 'Portfolio'">{{ kindLabels[t.kind] }}</span></td>
                    <td data-label="Seguradora">{{ t.insurerName || '—' }}</td>
                    <td data-label="Atualizado" class="nowrap">{{ dateTime(t.updatedAt ?? t.createdAt) }}</td>
                    <td data-label="Situação">@if (t.isActive) { <span class="badge badge--success">Visível</span> } @else { <span class="badge">Oculto</span> }</td>
                    <td class="actions">
                      <button class="btn btn--ghost btn--icon" type="button" title="Editar" aria-label="Editar" (click)="router.navigate(['/vitta/modelos', t.id])"><vt-icon name="edit" [size]="16" /></button>
                      <button class="btn btn--sm btn--ghost" type="button" (click)="toggle(t)">{{ t.isActive ? 'Ocultar' : 'Mostrar' }}</button>
                      <button class="btn btn--ghost btn--icon" type="button" title="Excluir" aria-label="Excluir" (click)="remove(t)"><vt-icon name="trash" [size]="16" /></button>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      </section>
    </div>
  `,
  styleUrl: './vitta-styles.scss',
})
export class VittaTemplates {
  private readonly api = inject(PlatformApi);
  private readonly toast = inject(ToastService);
  protected readonly router = inject(Router);
  protected readonly kinds: ImportTemplateKind[] = ['Portfolio', 'Prospects'];
  protected readonly kindLabels: Record<string, string> = IMPORT_TEMPLATE_KIND_LABELS;
  protected readonly list = signal<LibraryTemplateDto[]>([]);
  protected readonly loading = signal(true);
  protected readonly filter = signal<ImportTemplateKind | ''>('');
  protected readonly visible = computed(() => this.list().filter(t => !this.filter() || t.kind === this.filter()));
  protected readonly dateTime = dateTime;

  constructor() {
    this.load();
  }

  private load(): void {
    this.api.templates().subscribe({
      next: l => { this.list.set(l); this.loading.set(false); },
      error: err => { this.loading.set(false); this.toast.error(err, 'Não foi possível carregar os modelos.'); },
    });
  }

  protected toggle(t: LibraryTemplateDto): void {
    this.api.setTemplateActive(t.id, !t.isActive).subscribe({
      next: () => { this.toast.success(t.isActive ? 'Modelo oculto para as corretoras.' : 'Modelo visível para as corretoras.'); this.load(); },
      error: err => this.toast.error(err, 'Não foi possível alterar.'),
    });
  }

  protected remove(t: LibraryTemplateDto): void {
    if (!confirm(`Excluir "${t.name}" da biblioteca? As cópias que as corretoras já fizeram continuam com elas.`)) return;
    this.api.deleteTemplate(t.id).subscribe({
      next: () => { this.toast.success('Modelo excluído.'); this.load(); },
      error: err => this.toast.error(err, 'Não foi possível excluir.'),
    });
  }
}
