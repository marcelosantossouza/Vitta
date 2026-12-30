import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, Injectable, output, signal } from '@angular/core';
import { Icon } from './icon';
import { Sheet } from './sheet';

/** Evento do Chrome/Edge/Samsung que deixa a pagina abrir a janela de instalar. */
interface InstallPromptEvent extends Event {
  prompt(): Promise<{ outcome: 'accepted' | 'dismissed' }>;
}

const DISMISSED_KEY = 'vitta.install.closed';

/**
 * Instalar o Vitta como app. O manifest entra por aqui (e nao no index.html) porque o mesmo site serve a home das
 * corretoras: quem visita a pagina de uma corretora nao deve receber o convite para instalar o Vitta.
 */
@Injectable({ providedIn: 'root' })
export class InstallApp {
  private readonly doc = inject(DOCUMENT);
  private readonly win = this.doc.defaultView;
  private readonly prompt = signal<InstallPromptEvent | null>(null);
  private readonly dismissed = signal(this.readDismissed());

  /** iPadOS se apresenta como Mac, mas tem tela de toque. */
  readonly isIos = /iPhone|iPad|iPod/.test(this.win?.navigator.userAgent ?? '')
    || (/Macintosh/.test(this.win?.navigator.userAgent ?? '') && (this.win?.navigator.maxTouchPoints ?? 0) > 1);
  private readonly isAndroid = /Android/.test(this.win?.navigator.userAgent ?? '');
  readonly installed = signal(
    !!this.win?.matchMedia?.('(display-mode: standalone)').matches || !!(this.win?.navigator as { standalone?: boolean } | undefined)?.standalone,
  );

  /** Da para instalar: o navegador ofereceu, ou e celular (la mostramos o passo a passo). */
  readonly available = computed(() => !this.installed() && (!!this.prompt() || this.isIos || this.isAndroid));
  /** Convite no topo: so no celular e so ate a pessoa fechar. O item do menu continua. */
  readonly invite = computed(() => this.available() && !this.dismissed() && (this.isIos || this.isAndroid));

  constructor() {
    this.win?.addEventListener('beforeinstallprompt', e => {
      e.preventDefault();
      this.prompt.set(e as InstallPromptEvent);
    });
    this.win?.addEventListener('appinstalled', () => {
      this.prompt.set(null);
      this.installed.set(true);
    });
  }

  /** Liga o manifest nesta pagina (depois do construtor, para nao perder o evento do navegador). */
  enable(): void {
    if (this.doc.querySelector('link[rel="manifest"]')) return;
    const link = this.doc.createElement('link');
    link.rel = 'manifest';
    link.href = '/manifest.json';
    const title = this.doc.createElement('meta');
    title.name = 'apple-mobile-web-app-title';
    title.content = 'Vitta';
    this.doc.head.append(link, title);
  }

  /** Abre a janela do navegador. Falso = nao ha janela; mostre o passo a passo. */
  async install(): Promise<boolean> {
    const event = this.prompt();
    if (!event) return false;
    this.prompt.set(null); // cada evento so pode ser usado uma vez
    await event.prompt();
    return true;
  }

  dismiss(): void {
    this.dismissed.set(true);
    try {
      localStorage.setItem(DISMISSED_KEY, '1');
    } catch {
      /* navegador sem armazenamento: some so nesta visita */
    }
  }

  private readDismissed(): boolean {
    try {
      return localStorage.getItem(DISMISSED_KEY) === '1';
    } catch {
      return false;
    }
  }
}

/** Passo a passo para quando o navegador nao abre a janela de instalar sozinho (sempre no iPhone). */
@Component({
  selector: 'vt-install-help',
  imports: [Sheet, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <vt-sheet title="Salvar o Vitta como app" (closed)="closed.emit()">
      @if (app.isIos) {
        <ol>
          <li>Abra esta página no <strong>Safari</strong>.</li>
          <li>Toque em <strong>Compartilhar</strong> <vt-icon name="upload" [size]="16" /> (pode estar dentro do botão <strong>•••</strong>).</li>
          <li>Role a lista e toque em <strong>Adicionar à Tela de Início</strong>.</li>
          <li>Toque em <strong>Adicionar</strong>.</li>
        </ol>
      } @else {
        <ol>
          <li>Abra esta página no <strong>Chrome</strong>.</li>
          <li>Toque no menu <strong>⋮</strong>, no alto da tela.</li>
          <li>Toque em <strong>Instalar app</strong> ou <strong>Adicionar à tela inicial</strong>.</li>
        </ol>
      }
      <p class="muted small">Na primeira vez, o app pode pedir seu e-mail e senha de novo.</p>
      <button class="btn btn--primary btn--block" type="button" (click)="closed.emit()">Entendi</button>
    </vt-sheet>
  `,
  styles: `ol { margin: 0 0 1rem; padding-left: 1.3rem; display: grid; gap: 0.7rem; line-height: 1.45; } vt-icon { vertical-align: -3px; }`,
})
export class InstallHelp {
  protected readonly app = inject(InstallApp);
  readonly closed = output<void>();
}
