import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, input, OnInit, output, signal } from '@angular/core';
import { BirthdayDto, SocialApi, problemMessage } from '@vitta/core';
import { Icon } from '../../shared/icon';
import { Sheet } from '../../shared/sheet';
import { ToastService } from '../../shared/toast.service';
import { shareOnWhatsApp, waLink } from '../../shared/whatsapp';

/** Aniversário de um cliente (#25): cartão com a marca da corretora, mensagem pronta e envio pelo WhatsApp do corretor. */
@Component({
  selector: 'vt-birthday-sheet',
  imports: [Icon, Sheet, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <vt-sheet [title]="'Aniversário de ' + b().firstName" (closed)="closed.emit()">
      <div class="bday">
        <div class="card-art">@if (cardUrl(); as src) { <img [src]="src" alt="Cartão de aniversário" /> } @else { <div class="skeleton"></div> }</div>
        <div class="info">
          <p class="who"><strong>{{ b().name }}</strong> faz {{ b().age }} anos em {{ b().date + 'T12:00' | date: "dd 'de' MMMM" }}.</p>
          @if (b().phone) { <p class="small muted">Celular: +{{ b().phone }}</p> }
          @else { <p class="small warn"><vt-icon name="alert" [size]="12" /> Sem celular no cadastro: você escolhe a conversa no WhatsApp.</p> }
          @if (sentAt(); as at) { <span class="badge badge--success"><vt-icon name="check" [size]="12" /> Enviado em {{ at | date: 'dd/MM HH:mm' }}</span> }
        </div>

        @if (!accepts()) {
          <div class="alert alert--warning"><vt-icon name="alert" [size]="18" />
            <span>{{ b().firstName }} pediu para não receber mensagens (LGPD). O envio fica bloqueado.</span></div>
        } @else {
          <label class="field">Mensagem
            <textarea rows="5" maxlength="1000" [value]="text()" (input)="text.set($any($event.target).value)"></textarea>
            <span class="hint">Mude só para este envio. A mensagem padrão fica em "Lista de clientes no WhatsApp", no topo da página.</span>
          </label>
          <div class="actions">
            <button class="btn btn--wa" type="button" [disabled]="busy()" (click)="sendWithCard()">
              <vt-icon name="whatsapp" [size]="18" /> Enviar com o cartão</button>
            @if (b().phone) {
              <a class="btn" [href]="link()" target="_blank" rel="noopener" (click)="openChat()">
                <vt-icon name="message" [size]="16" /> Abrir a conversa com {{ b().firstName }}</a>
            }
          </div>
          <p class="small muted">"Enviar com o cartão": no celular, abre o WhatsApp com a imagem e o texto e você escolhe {{ b().firstName }}.
            "Abrir a conversa": vai direto para {{ b().firstName }} só com o texto (bom no computador).</p>
        }

        <label class="check small">
          <input type="checkbox" [checked]="!accepts()" (change)="toggleOptOut($any($event.target).checked)" />
          {{ b().firstName }} não quer receber mensagens (aniversário e datas especiais)
        </label>
      </div>
    </vt-sheet>
  `,
  styles: `
    .bday { display: grid; gap: 0.9rem; }
    .card-art { width: 100%; max-width: 320px; aspect-ratio: 1; border-radius: var(--vt-radius-sm); overflow: hidden; background: var(--vt-bg);
      img, .skeleton { width: 100%; height: 100%; display: block; } }
    .info p { margin: 0 0 0.2rem; }
    .warn { color: var(--vt-warning-text, #9a5b00); }
    .actions { display: flex; gap: 0.6rem; flex-wrap: wrap; }
    .btn--wa { background: #15803d; border-color: #15803d; color: #fff; gap: 0.45rem; &:hover:not(:disabled) { background: #166534; } }
  `,
})
export class BirthdaySheet implements OnInit {
  private readonly api = inject(SocialApi);
  private readonly toast = inject(ToastService);

  readonly b = input.required<BirthdayDto>();
  readonly closed = output<void>();
  /** Enviado ou preferência mudada: o calendário recarrega. */
  readonly changed = output<void>();

  protected readonly cardUrl = signal<string | null>(null);
  protected readonly text = signal('');
  protected readonly busy = signal(false);
  protected readonly accepts = signal(true);
  protected readonly sentAt = signal<string | null>(null);
  private card: Blob | null = null;

  constructor() {
    inject(DestroyRef).onDestroy(() => { const u = this.cardUrl(); if (u) URL.revokeObjectURL(u); });
  }

  ngOnInit(): void {
    const b = this.b();
    this.text.set(b.text);
    this.accepts.set(b.acceptsMessages);
    this.sentAt.set(b.sentAt);
    this.api.birthdayCard(b.clientId).subscribe({
      next: blob => { this.card = blob; this.cardUrl.set(URL.createObjectURL(blob)); },
      error: () => undefined,
    });
  }

  protected link(): string {
    return waLink(this.text(), this.b().phone);
  }

  protected async sendWithCard(): Promise<void> {
    if (!this.card) { this.toast.error('O cartão ainda está carregando.'); return; }
    this.busy.set(true);
    const result = await shareOnWhatsApp({ image: this.card, fileName: `aniversario-${this.b().firstName.toLowerCase()}.png`, text: this.text(), phone: this.b().phone });
    this.busy.set(false);
    if (result === 'cancelled') return;
    if (result === 'fallback') this.toast.success('Cartão baixado e mensagem copiada: anexe a imagem na conversa.');
    this.markSent();
  }

  protected openChat(): void {
    this.markSent();
  }

  private markSent(): void {
    if (this.sentAt()) return;
    this.api.markBirthdaySent(this.b().clientId, Number(this.b().date.slice(0, 4))).subscribe({
      next: () => { this.sentAt.set(new Date().toISOString()); this.changed.emit(); },
      error: err => this.toast.error(problemMessage(err)),
    });
  }

  protected toggleOptOut(optOut: boolean): void {
    this.api.setClientMessages(this.b().clientId, !optOut).subscribe({
      next: () => { this.accepts.set(!optOut); this.changed.emit(); },
      error: err => this.toast.error(problemMessage(err)),
    });
  }
}
