import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, OnInit, output, signal } from '@angular/core';
import { PasskeyCancelled, PasskeyDto, PasskeyService, problemMessage } from '@vitta/core';
import { Icon } from './icon';
import { Sheet } from './sheet';
import { ToastService } from './toast.service';

/** Mensagem para a pessoa; nula quando ela só fechou a janela. */
export function passkeyMessage(e: unknown): string | null {
  if (e instanceof PasskeyCancelled) return null;
  return problemMessage(e, e instanceof Error && !('status' in e) ? e.message : 'Não foi possível usar o rosto ou a digital.');
}

/** Ativar e remover aparelhos que entram com rosto ou digital (#39). */
@Component({
  selector: 'vt-passkey-sheet',
  imports: [Sheet, Icon, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <vt-sheet title="Entrar com rosto ou digital" (closed)="closed.emit()">
      <div class="body">
        <p>Entre no Vitta sem digitar a senha. Seu rosto e sua digital ficam só no aparelho: o Vitta não recebe nem guarda.</p>
        @if (keys.currentId() && isListed()) {
          <div class="alert alert--success"><vt-icon name="check" [size]="18" /><span>Ativado neste aparelho.</span></div>
        } @else if (keys.available()) {
          <button class="btn btn--primary btn--block btn--lg" type="button" [disabled]="busy()" (click)="enable()">
            <vt-icon name="fingerprint" [size]="20" /> {{ busy() ? 'Aguardando…' : 'Ativar neste aparelho' }}</button>
          <p class="muted small">Ative só em aparelho seu: quem desbloqueia este aparelho consegue entrar no Vitta.</p>
        } @else {
          <p class="muted">Este aparelho ou navegador não oferece rosto ou digital. No celular, confira se o bloqueio de tela está ligado.</p>
        }
        @if (list().length) {
          <strong>Aparelhos ativados</strong>
          <ul>
            @for (k of list(); track k.id) {
              <li><span>{{ k.deviceName }}{{ k.id === keys.currentId() ? ' (este)' : '' }}
                <small class="muted">{{ k.lastUsedAt ? 'Último uso ' + (k.lastUsedAt | date: 'dd/MM/yyyy HH:mm') : 'Ativado em ' + (k.createdAt | date: 'dd/MM/yyyy') }}</small></span>
                <button class="btn btn--sm btn--ghost" type="button" [disabled]="busy()" (click)="remove(k)">Remover</button></li>
            }
          </ul>
        }
      </div>
    </vt-sheet>
  `,
  styles: `
    .body { display: grid; gap: 0.9rem; p { margin: 0; line-height: 1.45; } }
    ul { list-style: none; margin: 0; padding: 0; }
    li { display: flex; align-items: center; gap: 0.6rem; padding: 0.5rem 0; border-top: 1px solid var(--vt-border); span { flex: 1; min-width: 0; } small { display: block; } }
  `,
})
export class PasskeySheet implements OnInit {
  protected readonly keys = inject(PasskeyService);
  private readonly toast = inject(ToastService);
  readonly closed = output<void>();
  protected readonly list = signal<PasskeyDto[]>([]);
  protected readonly busy = signal(false);

  ngOnInit(): void {
    this.load();
  }

  protected isListed(): boolean {
    return this.list().some(k => k.id === this.keys.currentId());
  }

  protected async enable(): Promise<void> {
    this.busy.set(true);
    try {
      await this.keys.enable();
      this.toast.success('Pronto! Na próxima vez, entre com o rosto ou a digital.');
      this.load();
    } catch (e) {
      const message = passkeyMessage(e);
      if (message) this.toast.error(message);
    } finally {
      this.busy.set(false);
    }
  }

  protected remove(k: PasskeyDto): void {
    if (!confirm(`Remover ${k.deviceName}? Nele, a entrada volta a ser com e-mail e senha.`)) return;
    this.busy.set(true);
    this.keys.remove(k.id).subscribe({
      next: () => {
        this.busy.set(false);
        if (k.id === this.keys.currentId()) this.keys.forget();
        this.load();
      },
      error: err => { this.busy.set(false); this.toast.error(err, 'Não foi possível remover.'); },
    });
  }

  private load(): void {
    this.keys.list().subscribe({ next: l => this.list.set(l), error: err => this.toast.error(err, 'Não foi possível carregar os aparelhos.') });
  }
}
