import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SocialApi } from '@vitta/core';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast.service';

/** Ver aniversários, datas especiais e posts do Vitta no Google Agenda ou no Calendário do iPhone (#26): endereço .ics só de leitura. */
@Component({
  selector: 'vt-calendar-link',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card cal">
      <button type="button" class="head" (click)="toggle()" [attr.aria-expanded]="open()">
        <vt-icon name="calendar" [size]="20" />
        <span><strong>Ver no Google Agenda</strong><small>Aniversários, datas especiais e posts também na agenda do celular</small></span>
        <vt-icon name="chevron-down" [size]="18" [class.rot]="open()" />
      </button>
      @if (open()) {
        <div class="body">
          @if (path() === undefined) {
            <div class="skeleton" style="height: 2.6rem"></div>
          } @else if (!path()) {
            <p>O Vitta cria um endereço só seu. A sua agenda lê esse endereço e mostra os eventos sozinha, sem você digitar nada.</p>
            <button class="btn btn--primary" type="button" (click)="create()" [disabled]="busy()">
              <vt-icon name="link" [size]="16" /> {{ busy() ? 'Criando…' : 'Criar meu endereço' }}</button>
          } @else {
            <div class="tabs" role="tablist">
              <button type="button" role="tab" [class.active]="tab() === 'google'" [attr.aria-selected]="tab() === 'google'" (click)="tab.set('google')">Google Agenda</button>
              <button type="button" role="tab" [class.active]="tab() === 'iphone'" [attr.aria-selected]="tab() === 'iphone'" (click)="tab.set('iphone')">Calendário do iPhone</button>
            </div>
            @if (tab() === 'google') {
              <ol>
                <li>Faça isto <strong>no computador</strong>: o aplicativo do Google Agenda no celular não deixa adicionar por endereço.</li>
                <li>Toque em <strong>Abrir o Google Agenda</strong> e confirme em <strong>Adicionar</strong>.</li>
                <li>Se não perguntar nada, copie o endereço e, no Google Agenda, use <strong>Outras agendas</strong>, <strong>+</strong>, <strong>De URL</strong>.</li>
                <li>No celular, os eventos aparecem sozinhos depois. Se não aparecerem, marque a agenda do Vitta no menu do aplicativo.</li>
              </ol>
              <div class="actions">
                <a class="btn btn--primary" [href]="googleUrl()" target="_blank" rel="noopener"><vt-icon name="calendar" [size]="16" /> Abrir o Google Agenda</a>
                <button class="btn" type="button" (click)="copy()"><vt-icon name="copy" [size]="16" /> Copiar endereço</button>
              </div>
            } @else {
              <ol>
                <li>No iPhone, toque em <strong>Assinar no iPhone</strong>.</li>
                <li>Confirme em <strong>Assinar</strong> e depois em <strong>Adicionar</strong>.</li>
              </ol>
              <div class="actions">
                <a class="btn btn--primary" [href]="webcalUrl()"><vt-icon name="calendar" [size]="16" /> Assinar no iPhone</a>
                <button class="btn" type="button" (click)="copy()"><vt-icon name="copy" [size]="16" /> Copiar endereço</button>
              </div>
            }
            <ul class="tips small">
              <li><vt-icon name="clock" [size]="13" /><span>O Google atualiza quando quer: uma mudança no Vitta pode levar <strong>várias horas</strong> para aparecer.</span></li>
              <li><vt-icon name="key" [size]="13" /><span><strong>Não passe o endereço para ninguém</strong>: quem tem ele vê o primeiro nome e o aniversário dos clientes. Se escapou, troque.</span></li>
              <li><vt-icon name="info" [size]="13" /><span>É só leitura: mudar algo na agenda não muda o Vitta.</span></li>
            </ul>
            <div class="actions">
              <button class="btn btn--sm btn--ghost" type="button" (click)="renew()" [disabled]="busy()">Trocar endereço</button>
              <button class="btn btn--sm btn--ghost" type="button" (click)="remove()" [disabled]="busy()">Desligar</button>
            </div>
          }
        </div>
      }
    </section>
  `,
  styles: `
    :host { display: block; margin-top: 0.75rem; }
    .cal { padding: 0; }
    .head { width: 100%; display: flex; align-items: center; gap: 0.75rem; padding: 0.9rem 1.1rem; background: none; border: 0; cursor: pointer;
      text-align: left; font: inherit; color: inherit;
      > vt-icon:first-child { color: var(--vt-primary); }
      span { flex: 1; display: grid; small { color: var(--vt-muted); font-size: max(0.85rem, var(--vt-fmin)); } }
      .rot { transform: rotate(180deg); } }
    .body { padding: 0 1.1rem 1.1rem; display: grid; gap: 0.8rem; justify-items: start; p { margin: 0; } }
    ol { margin: 0; padding-left: 1.25rem; display: grid; gap: 0.4rem; }
    .actions { display: flex; flex-wrap: wrap; gap: 0.5rem; }
    .tips { list-style: none; margin: 0; padding: 0; display: grid; gap: 0.3rem; color: var(--vt-muted);
      li { display: flex; gap: 0.4rem; align-items: flex-start; } vt-icon { margin-top: 2px; flex-shrink: 0; } }
  `,
})
export class CalendarLink {
  private readonly api = inject(SocialApi);
  private readonly toast = inject(ToastService);

  protected readonly open = signal(false);
  protected readonly busy = signal(false);
  /** undefined = ainda não carregou; null = desligada. */
  protected readonly path = signal<string | null | undefined>(undefined);
  protected readonly tab = signal<'google' | 'iphone'>(/iPhone|iPad/.test(navigator.userAgent) ? 'iphone' : 'google');
  protected readonly url = computed(() => `${location.origin}${this.path()}`);
  protected readonly webcalUrl = computed(() => this.url().replace(/^https?:/, 'webcal:'));
  protected readonly googleUrl = computed(() => `https://calendar.google.com/calendar/r?cid=${encodeURIComponent(this.webcalUrl())}`);

  protected toggle(): void {
    this.open.update(o => !o);
    if (this.open() && this.path() === undefined) {
      this.api.calendarLink().subscribe({
        next: r => this.path.set(r.path),
        error: err => { this.open.set(false); this.toast.error(err); },
      });
    }
  }

  protected create(done = 'Endereço criado.'): void {
    this.busy.set(true);
    this.api.createCalendarLink().subscribe({
      next: r => { this.busy.set(false); this.path.set(r.path); this.toast.success(done); },
      error: err => { this.busy.set(false); this.toast.error(err); },
    });
  }

  protected renew(): void {
    if (confirm('Trocar o endereço? O atual para de funcionar e você precisa adicionar o novo na sua agenda.')) this.create('Endereço trocado.');
  }

  protected remove(): void {
    if (!confirm('Desligar? A sua agenda deixa de receber os eventos do Vitta.')) return;
    this.busy.set(true);
    this.api.removeCalendarLink().subscribe({
      next: r => { this.busy.set(false); this.path.set(r.path); this.toast.success('Agenda desligada.'); },
      error: err => { this.busy.set(false); this.toast.error(err); },
    });
  }

  protected copy(): void {
    navigator.clipboard.writeText(this.url()).then(() => this.toast.success('Endereço copiado.'), () => this.toast.error('Não foi possível copiar.'));
  }
}
