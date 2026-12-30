import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, input, OnInit, output, signal } from '@angular/core';
import { PostQueueDto, QueueClientDto, ProspectsApi, SocialApi, SocialPostDto, problemMessage } from '@vitta/core';
import { Icon } from '../../shared/icon';
import { PhonePipe } from '../../shared/pipes';
import { Sheet } from '../../shared/sheet';
import { ToastService } from '../../shared/toast.service';
import { waLink } from '../../shared/whatsapp';

/** O que fica no aparelho: o celular pode fechar o Vitta enquanto o corretor está no WhatsApp. */
interface Saved {
  /** Texto mudado pelo corretor e o original de quando mudou (post editado depois = volta ao novo original). */
  body?: string;
  original?: string;
  /** Conversa aberta, esperando o "Enviei". */
  opened?: string | null;
  /** Confirmados que ainda não chegaram ao servidor (sem internet). */
  unsynced?: string[];
  /** Caixa "Incluir prospects" marcada. */
  prospects?: boolean;
}

/**
 * Envia um post para os clientes, um a um (#33): abre a conversa pelo telefone do cadastro, com o texto pronto. O corretor
 * toca em enviar no WhatsApp, volta e confirma. O WhatsApp não avisa o Vitta se a mensagem saiu, por isso a confirmação.
 */
@Component({
  selector: 'vt-post-queue',
  imports: [Icon, Sheet, DatePipe, PhonePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:visibilitychange)': 'sync()', '(window:online)': 'sync()' },
  template: `
    <vt-sheet title="Enviar para clientes" (closed)="close()">
      @if (error(); as message) {
        <div class="alert alert--danger"><vt-icon name="alert" [size]="18" /><span>{{ message }}</span></div>
      } @else if (!data()) {
        <div class="skeleton" style="height: 14rem"></div>
      } @else {
        <div class="queue">
          <div>
            <div class="progress-head"><strong>{{ post().headline }}</strong><span>{{ sentCount() }} de {{ total() }} enviados</span></div>
            <progress [value]="total() - pending().length" [max]="total() || 1" aria-label="Progresso do envio"></progress>
          </div>

          @if (syncFailed() && unsynced().length) {
            <div class="alert alert--warning"><vt-icon name="alert" [size]="18" />
              <span>{{ unsynced().length }} envio(s) ainda não registrado(s). O Vitta tenta de novo quando a internet voltar.</span></div>
          }

          @if (current(); as c) {
            @if (paused()) {
              <div class="card stop">
                <strong>Você já enviou {{ sentToday() }} mensagens hoje.</strong>
                <p>Sugerimos continuar amanhã: muitas mensagens iguais no mesmo dia aumentam o risco de o WhatsApp bloquear o seu número. O progresso fica salvo.</p>
                <div class="actions">
                  <button class="btn btn--primary" type="button" (click)="close()">Continuar amanhã</button>
                  <button class="btn" type="button" (click)="ignoreLimit.set(true)">Enviar mais agora</button>
                </div>
              </div>
            } @else {
              <div class="card who">
                <div><strong class="name">{{ c.name }}</strong>
                  @if (c.isProspect) { <span class="badge badge--info">Prospect{{ c.askedContact ? ' · pediu contato' : '' }}</span> }<span class="phone">{{ c.phone | phone }}</span></div>
                @if (opened()) {
                  <p class="ask">Enviou a mensagem para {{ c.name }}?</p>
                  @if (next(); as n) {
                    <a class="btn btn--wa big" [href]="link(n)" target="vitta-whatsapp" (click)="confirmAndOpen(c, n)">
                      <vt-icon name="check" [size]="18" /> Enviei, abrir {{ n.name }}</a>
                  }
                  <div class="actions">
                    <button class="btn" [class.btn--wa]="!next()" type="button" (click)="confirm(c)"><vt-icon name="check" [size]="16" /> Enviei</button>
                    <a class="btn" [href]="link(c)" target="vitta-whatsapp"><vt-icon name="refresh" [size]="16" /> Abrir de novo</a>
                    <button class="btn btn--ghost" type="button" (click)="cancelOpened()">Não enviei</button>
                  </div>
                } @else {
                  <pre class="message">{{ text(c) }}</pre>
                  <a class="btn btn--wa big" [href]="link(c)" target="vitta-whatsapp" (click)="open(c)">
                    <vt-icon name="whatsapp" [size]="18" /> Abrir a conversa</a>
                  <p class="small muted">No WhatsApp, toque em enviar e volte para o Vitta.</p>
                  <div class="actions">
                    <button class="btn btn--sm" type="button" [disabled]="busy()" (click)="skip(c)">Pular</button>
                    <button class="btn btn--sm btn--ghost" type="button" [disabled]="busy()" (click)="optOut(c)">Não quer receber mensagens</button>
                  </div>
                }
              </div>
            }
          } @else {
            <div class="card stop">
              <strong>{{ total() ? 'Todos da lista foram atendidos.' : 'Ninguém para enviar.' }}</strong>
              <p>{{ total() ? sentCount() + ' enviado(s), ' + (total() - sentCount()) + ' pulado(s).' : 'Confira o celular no cadastro dos clientes.' }}</p>
            </div>
          }

          <label class="check small"><input type="checkbox" [checked]="onlyActive()" [disabled]="!!opened()" (change)="onlyActive.set($any($event.target).checked); finishIfDone()" />
            Só clientes com apólice ativa</label>
          @if (data()!.prospectCount || prospects()) {
            <div class="prospects">
              <label class="check"><input type="checkbox" [checked]="prospects()" [disabled]="busy() || !!opened() || unsynced().length > 0" (change)="toggleProspects($any($event.target).checked)" />
                <strong>Incluir prospects ({{ data()!.prospectCount }})</strong></label>
              @if (prospects()) {
                <p class="small muted">Vão depois dos clientes, começando por quem pediu contato. Prefira quem já conhece você:
                  mensagem para quem não espera aumenta o risco de o WhatsApp bloquear o seu número. Use "Pular" nos outros.</p>
              }
            </div>
          }

          <details>
            <summary>Mudar o texto</summary>
            <label class="field">Mensagem (a saudação com o nome entra antes)
              <textarea rows="9" maxlength="2500" [value]="body()" (input)="editBody($any($event.target).value)"></textarea>
              @if (data()!.link) { <span class="hint">Deixe o link no começo: é ele que mostra a arte do post no WhatsApp.</span> }
            </label>
            @if (body() !== data()!.body) { <button class="btn btn--sm" type="button" (click)="editBody(data()!.body)">Voltar ao texto original</button> }
          </details>

          <details>
            <summary>Ver a lista ({{ total() }})</summary>
            <ul>
              @for (c of listed(); track c.clientId) {
                <li><span>{{ c.name }}{{ c.isProspect ? ' (prospect)' : '' }}<small class="muted">{{ c.phone | phone }}</small></span>
                  @if (c.status) {
                    <span class="small muted">{{ c.status === 'Sent' ? 'Enviado' : 'Pulado' }} {{ c.at | date: 'dd/MM HH:mm' }}</span>
                    <button class="link-btn" type="button" [disabled]="busy()" (click)="undo(c)">Desfazer</button>
                  } @else { <span class="small muted">Falta enviar</span> }
                </li>
              }
            </ul>
            @if (total() > listed().length) { <p class="small muted">E mais {{ total() - listed().length }} para enviar.</p> }
          </details>

          @if (excluded(); as e) { <p class="small muted">Fora da lista: {{ e }}.</p> }
          @if (canFinish()) {
            <button class="btn btn--sm finish" type="button" [disabled]="busy()" (click)="finish()">Encerrar o envio sem mandar para os outros</button>
          }
        </div>
      }
    </vt-sheet>
  `,
  styles: `
    .queue { display: grid; grid-template-columns: minmax(0, 1fr); gap: 0.9rem; p { margin: 0; } }
    .progress-head { display: flex; justify-content: space-between; gap: 0.75rem; span { white-space: nowrap; color: var(--vt-muted); } }
    progress { width: 100%; height: 8px; accent-color: #15803d; }
    .who, .stop { display: grid; grid-template-columns: minmax(0, 1fr); gap: 0.75rem; }
    .name { display: block; font-size: 1.15rem; }
    .phone { font-size: 1.05rem; }
    li small { display: block; font-size: max(0.8125rem, var(--vt-fmin)); }
    .prospects { display: grid; gap: 0.35rem; }
    .ask { font-weight: 600; }
    .message { white-space: pre-wrap; overflow-wrap: anywhere; font: inherit; font-size: max(0.875rem, var(--vt-fmin)); margin: 0; padding: 0.75rem; max-height: 200px; overflow: auto;
      border-radius: 10px; background: var(--vt-surface-2); border: 1px solid var(--vt-border); }
    .actions { display: flex; flex-wrap: wrap; gap: 0.5rem; }
    .big { width: 100%; justify-content: center; min-height: 48px; white-space: normal; overflow-wrap: anywhere; }
    .btn--wa { background: #15803d; border-color: #15803d; color: #fff; gap: 0.45rem; &:hover:not(:disabled) { background: #166534; } }
    @media (pointer: coarse) { summary { padding: 0.6rem 0; } .link-btn { min-height: 38px; } }
    summary { cursor: pointer; font-weight: 600; font-size: max(0.9rem, var(--vt-fmin)); }
    details .field { margin: 0.6rem 0; }
    ul { list-style: none; margin: 0.5rem 0 0; padding: 0; max-height: 260px; overflow: auto; }
    li { display: flex; align-items: center; gap: 0.6rem; padding: 0.45rem 0; border-top: 1px solid var(--vt-border); span:first-child { flex: 1; min-width: 0; overflow-wrap: anywhere; } }
    .link-btn { border: 0; background: none; color: var(--vt-primary); font: inherit; font-size: max(0.8125rem, var(--vt-fmin)); font-weight: 600; cursor: pointer; padding: 0; }
    .finish { justify-self: start; }
  `,
})
export class PostQueue implements OnInit {
  private readonly api = inject(SocialApi);
  private readonly prospectsApi = inject(ProspectsApi);
  private readonly toast = inject(ToastService);

  readonly post = input.required<SocialPostDto>();
  readonly closed = output<void>();
  /** O post saiu para todos: o calendário recarrega. */
  readonly changed = output<void>();

  protected readonly data = signal<PostQueueDto | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly body = signal('');
  protected readonly onlyActive = signal(false);
  protected readonly prospects = signal(false);
  protected readonly ignoreLimit = signal(false);
  protected readonly opened = signal<string | null>(null);
  protected readonly unsynced = signal<string[]>([]);
  protected readonly syncFailed = signal(false);
  private readonly sentNow = signal(0);
  private readonly syncing = new Set<string>();
  private finished = false;

  protected readonly clients = computed(() => (this.data()?.clients ?? []).filter(c => c.isProspect || !this.onlyActive() || c.hasActivePolicy));
  /** Listas de prospects podem ter milhares: mostra os já atendidos e os próximos 200. */
  protected readonly listed = computed(() => {
    let left = 200;
    return this.clients().filter(c => c.status || left-- > 0);
  });
  protected readonly total = computed(() => this.clients().length);
  protected readonly pending = computed(() => this.clients().filter(c => !c.status));
  protected readonly sentCount = computed(() => this.clients().filter(c => c.status === 'Sent').length);
  protected readonly sentToday = computed(() => (this.data()?.sentToday ?? 0) + this.sentNow());
  protected readonly current = computed(() => this.pending().find(c => c.clientId === this.opened()) ?? this.pending()[0] ?? null);
  /** Limite do dia atingido (a conversa já aberta ainda pode ser confirmada). */
  protected readonly paused = computed(() => !this.opened() && !this.ignoreLimit() && this.sentToday() >= (this.data()?.suggestedPerDay ?? Infinity));
  /** Próximo a abrir junto com o "Enviei"; nenhum quando este envio completa o limite do dia. */
  protected readonly next = computed(() => {
    const limit = this.data()?.suggestedPerDay ?? Infinity;
    return !this.ignoreLimit() && this.sentToday() + 1 >= limit ? null
      : this.pending().find(c => c.clientId !== this.current()?.clientId) ?? null;
  });
  protected readonly excluded = computed(() => {
    const d = this.data();
    return !d ? '' : [
      d.withoutPhone ? `${d.withoutPhone} sem celular` : '',
      d.optedOut ? `${d.optedOut} que não querem mensagens` : '',
      d.samePhone ? `${d.samePhone} com o mesmo celular de outro cliente` : '',
    ].filter(Boolean).join(', ');
  });
  protected readonly canFinish = computed(() => this.sentCount() > 0 && this.pending().length > 0 && !this.opened() && this.whatsAppPending());

  ngOnInit(): void {
    this.fetch(this.load().prospects ?? false);
  }

  protected toggleProspects(on: boolean): void {
    this.busy.set(true);
    this.fetch(on);
  }

  private fetch(prospects: boolean): void {
    this.api.postQueue(this.post().id, prospects).subscribe({
      next: d => {
        const saved = this.load();
        this.busy.set(false);
        this.prospects.set(prospects);
        const waiting = (saved.unsynced ?? []).filter(id => d.clients.some(c => c.clientId === id && c.status !== 'Sent'));
        this.body.set(saved.body && saved.original === d.body ? saved.body : d.body);
        this.data.set(d);
        waiting.forEach(id => this.setStatus(id, 'Sent'));
        this.sentNow.set(waiting.length);
        this.unsynced.set(waiting);
        this.opened.set(this.pending().some(c => c.clientId === saved.opened) ? saved.opened! : null);
        this.save();
        this.sync();
      },
      error: err => {
        if (!this.data()) {
          this.error.set(problemMessage(err));
          return;
        }
        // A caixa volta ao que estava: o navegador já a tinha mudado.
        const before = this.prospects();
        this.prospects.set(!before);
        setTimeout(() => this.prospects.set(before));
        this.fail(err);
      },
    });
  }

  protected text(c: QueueClientDto): string {
    return `${c.greeting}\n\n${this.body().trim()}`;
  }

  protected link(c: QueueClientDto): string {
    return waLink(this.text(c), c.phone);
  }

  protected editBody(value: string): void {
    this.body.set(value);
    this.save();
  }

  // Nos links, o estado da tela muda só depois do toque (setTimeout): trocar o href antes abriria a conversa errada.
  // O que está no aparelho é gravado já, porque o celular pode suspender o Vitta ao abrir o WhatsApp.
  protected open(c: QueueClientDto): void {
    this.save({ opened: c.clientId });
    setTimeout(() => this.opened.set(c.clientId));
  }

  protected confirmAndOpen(c: QueueClientDto, next: QueueClientDto): void {
    this.save({ opened: next.clientId, unsynced: [...this.unsynced(), c.clientId] });
    setTimeout(() => this.markSent(c, next.clientId));
  }

  protected confirm(c: QueueClientDto): void {
    this.markSent(c, null);
  }

  protected cancelOpened(): void {
    this.opened.set(null);
    this.save();
  }

  private markSent(c: QueueClientDto, opened: string | null): void {
    this.setStatus(c.clientId, 'Sent');
    this.sentNow.update(n => n + 1);
    this.unsynced.update(ids => [...ids, c.clientId]);
    this.opened.set(opened);
    this.save();
    this.sync();
  }

  /** Registra no servidor os envios confirmados; sem internet, ficam guardados para a próxima vez. */
  protected sync(): void {
    for (const id of this.unsynced().filter(x => !this.syncing.has(x))) {
      this.syncing.add(id);
      this.api.markDelivery(this.post().id, id, false).subscribe({
        next: () => this.synced(id),
        error: (err: unknown) => {
          this.syncing.delete(id);
          // 4xx não se resolve repetindo (ex.: post desaprovado); falha de rede ou do servidor, sim.
          if (err instanceof HttpErrorResponse && err.status >= 400 && err.status < 500 && err.status !== 401 && err.status !== 429) {
            this.unsynced.update(ids => ids.filter(x => x !== id));
            this.setStatus(id, null);
            this.sentNow.update(n => n - 1);
            this.save();
            this.toast.error(problemMessage(err));
          } else {
            this.syncFailed.set(true);
          }
        },
      });
    }
  }

  private synced(id: string): void {
    this.syncing.delete(id);
    this.syncFailed.set(false);
    this.unsynced.update(ids => ids.filter(x => x !== id));
    this.save();
    this.finishIfDone();
  }

  protected skip(c: QueueClientDto): void {
    this.busy.set(true);
    this.api.markDelivery(this.post().id, c.clientId, true).subscribe({
      next: () => { this.busy.set(false); this.setStatus(c.clientId, 'Skipped'); this.finishIfDone(); },
      error: err => this.fail(err),
    });
  }

  protected optOut(c: QueueClientDto): void {
    if (!confirm(`Marcar que ${c.name} não quer receber mensagens?${c.isProspect ? '' : ' Vale também para aniversário e datas especiais.'}`)) return;
    this.busy.set(true);
    (c.isProspect ? this.prospectsApi.setMessages(c.clientId, false) : this.api.setClientMessages(c.clientId, false)).subscribe({
      next: () => {
        this.busy.set(false);
        this.data.update(d => d && { ...d, clients: d.clients.filter(x => x.clientId !== c.clientId), optedOut: d.optedOut + 1,
          prospectCount: d.prospectCount - (c.isProspect ? 1 : 0) });
        this.finishIfDone();
      },
      error: err => this.fail(err),
    });
  }

  protected undo(c: QueueClientDto): void {
    if (this.unsynced().includes(c.clientId)) {
      this.toast.error('Este envio ainda está sendo registrado. Tente de novo em instantes.');
      return;
    }
    this.busy.set(true);
    this.api.undoDelivery(this.post().id, c.clientId).subscribe({
      next: () => { this.busy.set(false); this.setStatus(c.clientId, null); },
      error: err => this.fail(err),
    });
  }

  private fail(err: unknown): void {
    this.busy.set(false);
    this.toast.error(problemMessage(err));
  }

  private setStatus(id: string, status: QueueClientDto['status']): void {
    const at = status ? new Date().toISOString() : null;
    this.data.update(d => d && { ...d, clients: d.clients.map(c => (c.clientId === id ? { ...c, status, at } : c)) });
  }

  private whatsAppPending(): boolean {
    return !this.finished && this.post().targets.some(t => t.channel === 'WhatsApp' && t.status !== 'Published');
  }

  /** Sem ninguém faltando: o post sai de "Para enviar hoje". */
  protected finishIfDone(): void {
    if (this.pending().length === 0 && this.sentCount() > 0 && this.unsynced().length === 0 && this.whatsAppPending()) {
      this.finish();
    }
  }

  protected finish(): void {
    this.finished = true;
    this.api.markWhatsAppSent(this.post().id).subscribe({
      next: () => {
        this.toast.success('Envio concluído.');
        this.changed.emit();
        if (this.pending().length) this.closed.emit();
      },
      error: err => { this.finished = false; this.fail(err); },
    });
  }

  protected close(): void {
    this.closed.emit();
  }

  private get key(): string {
    return `vitta.post-queue.${this.post().id}`;
  }

  private load(): Saved {
    try {
      return JSON.parse(localStorage.getItem(this.key) ?? '{}') as Saved;
    } catch {
      return {};
    }
  }

  private save(change: Partial<Saved> = {}): void {
    const original = this.data()?.body;
    const state: Saved = {
      opened: this.opened(), unsynced: this.unsynced(), ...(this.prospects() ? { prospects: true } : {}),
      ...(this.body() !== original ? { body: this.body(), original } : {}), ...change,
    };
    try {
      if (state.opened || state.unsynced?.length || state.body !== undefined || state.prospects) {
        localStorage.setItem(this.key, JSON.stringify(state));
      } else {
        localStorage.removeItem(this.key);
      }
    } catch {
      // Sem espaço ou navegação privada: a fila funciona, só não lembra a conversa aberta.
    }
  }
}
