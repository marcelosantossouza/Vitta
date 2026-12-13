import { ChangeDetectionStrategy, Component, inject, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AccountApi, LEGAL_VERSION_LABEL, problemMessage } from '@vitta/core';
import { Icon } from '../shared/icon';

/** Administrador ainda não aceitou a versão vigente dos termos (corretora antiga ou texto atualizado): pede o aceite. */
@Component({
  selector: 'vt-legal-consent',
  imports: [RouterLink, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="dialog-backdrop">
      <div class="dialog" role="dialog" aria-modal="true" aria-labelledby="legal-title">
        <h2 id="legal-title"><vt-icon name="shield" [size]="20" /> Termos de uso e proteção de dados</h2>
        <p>Para continuar usando o Vitta, leia e aceite, em nome da corretora, os documentos de {{ version }}:</p>
        <ul>
          <li><a routerLink="/termos" target="_blank">Termos de uso</a></li>
          <li><a routerLink="/privacidade" target="_blank">Política de privacidade</a></li>
          <li><a routerLink="/tratamento-de-dados" target="_blank">Acordo de tratamento de dados (LGPD)</a></li>
        </ul>
        <p class="muted small">Eles explicam como cuidamos dos dados da sua corretora e dos seus clientes, pagamento, cancelamento e exportação dos dados.</p>
        <label class="check"><input type="checkbox" [checked]="checked()" (change)="checked.set($any($event.target).checked)" />
          Li e aceito os três documentos.</label>
        @if (error(); as e) { <div class="alert alert--danger"><vt-icon name="alert" [size]="18" /><span>{{ e }}</span></div> }
        <div class="dialog__actions">
          <button class="btn btn--ghost" type="button" (click)="later.emit()">Agora não</button>
          <button class="btn btn--primary" type="button" [disabled]="!checked() || busy()" (click)="accept()">{{ busy() ? 'Registrando…' : 'Aceitar e continuar' }}</button>
        </div>
      </div>
    </div>
  `,
  styles: `
    h2 { display: flex; align-items: center; gap: 0.5rem; margin: 0 0 0.6rem; font-size: 1.15rem; vt-icon { color: var(--vt-primary); } }
    ul { margin: 0.2rem 0 0.6rem; padding-left: 1.2rem; display: grid; gap: 0.3rem; a { color: var(--vt-primary); font-weight: 600; } }
    p { margin: 0.4rem 0; }
    .check { margin: 0.6rem 0; font-weight: 600; }
    .dialog__actions { display: flex; justify-content: flex-end; gap: 0.6rem; flex-wrap: wrap; margin-top: 0.6rem; }
  `,
})
export class LegalConsent {
  private readonly api = inject(AccountApi);
  readonly done = output<void>();
  readonly later = output<void>();
  protected readonly version = LEGAL_VERSION_LABEL;
  protected readonly checked = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected accept(): void {
    this.busy.set(true);
    this.api.acceptLegal().subscribe({
      next: () => this.done.emit(),
      error: err => { this.busy.set(false); this.error.set(problemMessage(err, 'Não foi possível registrar o aceite.')); },
    });
  }
}
