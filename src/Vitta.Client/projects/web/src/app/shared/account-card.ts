import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AccountApi, AuthService, LEGAL_VERSION_LABEL, LegalStatusDto, problemMessage } from '@vitta/core';
import { Icon } from './icon';
import { ToastService } from './toast.service';

/** "Sua conta" em Meu plano (#20): termos aceitos, exportar todos os dados e cancelar a conta. */
@Component({
  selector: 'vt-account-card',
  imports: [Icon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card account">
      <header><h2>Sua conta</h2></header>
      <div class="rows">
        <div class="row">
          <vt-icon name="shield" [size]="20" />
          <div>
            <strong>Termos e proteção de dados</strong>
            @if (legal(); as l) {
              @if (l.needsAcceptance) { <p class="muted">Versão de {{ version }} ainda não aceita.</p> }
              @else { <p class="muted">Aceitos em {{ date(l.acceptedAt) }}{{ l.acceptedBy ? ' por ' + l.acceptedBy : '' }} (versão de {{ version }}).</p> }
            }
            <p class="links"><a routerLink="/termos" target="_blank">Termos</a> · <a routerLink="/privacidade" target="_blank">Privacidade</a> ·
              <a routerLink="/tratamento-de-dados" target="_blank">Tratamento de dados</a></p>
          </div>
        </div>
        <div class="row">
          <vt-icon name="download" [size]="20" />
          <div>
            <strong>Exportar todos os dados</strong>
            <p class="muted">Um arquivo .zip com clientes, apólices, comissões, ocorrências e o resto, em planilhas (.csv) e .json. Os dados são seus.</p>
          </div>
          <button class="btn" type="button" (click)="exportData()" [disabled]="exporting()">{{ exporting() ? 'Gerando…' : 'Exportar' }}</button>
        </div>
        <div class="row">
          <vt-icon name="x" [size]="20" />
          <div>
            <strong>Cancelar a conta</strong>
            @if (canceled()) {
              <p class="muted">Conta cancelada em {{ date(legal()?.canceledAt ?? null) }}. O sistema está só leitura; fale com a Vitta para voltar.</p>
            } @else {
              <p class="muted">O sistema fica só leitura e nada é apagado: dá para consultar e exportar depois. A assinatura é encerrada.</p>
            }
          </div>
          @if (!canceled()) { <button class="btn btn--danger-ghost" type="button" (click)="canceling.set(true)">Cancelar conta</button> }
        </div>
      </div>
    </section>

    @if (canceling()) {
      <div class="dialog-backdrop" (click)="canceling.set(false)">
        <div class="dialog" role="dialog" aria-modal="true" aria-labelledby="cancel-title" (click)="$event.stopPropagation()">
          <h2 id="cancel-title">Cancelar a conta da corretora</h2>
          <p>Antes, recomendamos <button class="link" type="button" (click)="exportData()">exportar os dados</button>.</p>
          <ul class="muted">
            <li>A cobrança é encerrada.</li>
            <li>Todos continuam entrando, mas só para consultar.</li>
            <li>Nada é apagado. Para eliminar os dados, peça por e-mail (até 30 dias).</li>
          </ul>
          <label class="field">Por que está cancelando? (opcional)
            <textarea rows="2" maxlength="500" [value]="reason()" (input)="reason.set($any($event.target).value)"></textarea></label>
          <label class="field">Para confirmar, digite o nome da corretora: <strong>{{ tenantName() }}</strong>
            <input [value]="confirm()" (input)="confirm.set($any($event.target).value)" autocomplete="off" /></label>
          @if (error(); as e) { <div class="alert alert--danger"><vt-icon name="alert" [size]="18" /><span>{{ e }}</span></div> }
          <div class="dialog__actions">
            <button class="btn btn--ghost" type="button" (click)="canceling.set(false)">Voltar</button>
            <button class="btn btn--danger" type="button" [disabled]="!confirmed() || busy()" (click)="cancel()">{{ busy() ? 'Cancelando…' : 'Cancelar a conta' }}</button>
          </div>
        </div>
      </div>
    }
  `,
  styles: `
    :host { display: block; }
    .account header h2 { margin: 0 0 0.6rem; font-size: 1.05rem; }
    .rows { display: grid; }
    .row { display: grid; grid-template-columns: auto 1fr auto; gap: 0.8rem; align-items: center; padding: 0.8rem 0; border-top: 1px solid var(--vt-border);
      > vt-icon { color: var(--vt-muted); align-self: start; margin-top: 2px; }
      p { margin: 0.15rem 0 0; font-size: max(0.9rem, var(--vt-fmin)); } .links a { color: var(--vt-primary); } }
    .btn--danger-ghost { color: var(--vt-danger); border-color: color-mix(in srgb, var(--vt-danger) 40%, transparent); background: transparent; }
    .link { border: 0; background: none; padding: 0; color: var(--vt-primary); font: inherit; text-decoration: underline; cursor: pointer; }
    .dialog h2 { margin: 0 0 0.5rem; font-size: 1.15rem; }
    .dialog ul { margin: 0.2rem 0 0.8rem; padding-left: 1.2rem; }
    .dialog .field { margin-bottom: 0.6rem; }
    .dialog__actions { display: flex; justify-content: flex-end; gap: 0.6rem; flex-wrap: wrap; }
    @media (max-width: 600px) { .row { grid-template-columns: auto 1fr; .btn { grid-column: 2; justify-self: start; } } }
  `,
})
export class AccountCard {
  private readonly api = inject(AccountApi);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);

  protected readonly version = LEGAL_VERSION_LABEL;
  protected readonly legal = signal<LegalStatusDto | null>(null);
  protected readonly canceled = computed(() => !!this.legal()?.canceledAt);
  protected readonly tenantName = computed(() => this.auth.currentUser()?.tenantName ?? '');
  protected readonly exporting = signal(false);
  protected readonly canceling = signal(false);
  protected readonly reason = signal('');
  protected readonly confirm = signal('');
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly confirmed = computed(() => norm(this.confirm()) !== '' && norm(this.confirm()) === norm(this.tenantName()));

  constructor() {
    this.load();
  }

  private load(): void {
    this.api.legalStatus().subscribe({ next: l => this.legal.set(l), error: () => undefined });
  }

  protected date(iso: string | null): string {
    return iso ? new Date(iso).toLocaleDateString('pt-BR') : '';
  }

  protected exportData(): void {
    this.exporting.set(true);
    this.api.exportData().subscribe({
      next: blob => {
        this.exporting.set(false);
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = `vitta-dados-${new Date().toISOString().slice(0, 10)}.zip`;
        a.click();
        setTimeout(() => URL.revokeObjectURL(url), 10_000);
      },
      error: err => { this.exporting.set(false); this.toast.error(problemMessage(err, 'Não foi possível exportar agora.')); },
    });
  }

  protected cancel(): void {
    this.busy.set(true);
    this.error.set(null);
    this.api.cancel(this.reason().trim() || null, this.confirm()).subscribe({
      next: () => {
        this.busy.set(false);
        this.canceling.set(false);
        this.toast.success('Conta cancelada. Seus dados continuam guardados.');
        this.load();
      },
      error: err => { this.busy.set(false); this.error.set(problemMessage(err, 'Não foi possível cancelar.')); },
    });
  }
}

function norm(s: string): string {
  return s.trim().replace(/\s+/g, ' ').toLocaleLowerCase('pt-BR');
}
