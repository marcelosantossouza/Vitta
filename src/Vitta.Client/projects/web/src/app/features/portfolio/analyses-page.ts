import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import {
  AuthService,
  ANALYSIS_EMAIL_LABELS, ANALYSIS_TRIGGER_LABELS, PortfolioAnalysesApi, PortfolioAnalysisDto, PortfolioAnalysisListItemDto, formatMonth, UsersApi, variation,
} from '@vitta/core';
import { EmptyState } from '../../shared/empty-state';
import { Icon } from '../../shared/icon';
import { BrlPipe, MonthPipe, PercentPipe } from '../../shared/pipes';
import { ToastService } from '../../shared/toast.service';

const EXTRA_KEY = 'vitta.analysis.extraRecipients';
const money = (v: number | null | undefined) =>
  v === null || v === undefined ? '—' : new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' }).format(v);

/** Histórico das análises da carteira com IA (só administradores). */
@Component({
  selector: 'vt-analyses-page',
  imports: [RouterLink, DatePipe, Icon, EmptyState, BrlPipe, MonthPipe, PercentPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page">
      <div>
        <a class="back-link" routerLink="/carteira"><vt-icon name="chevron-left" [size]="16" /> Carteira</a>
      </div>
      <div class="page-header">
        <div>
          <h1>Análises da carteira</h1>
          <p class="subtitle">
            Os números são calculados pela Vitta; a IA só escreve o comentário. Sai toda segunda de manhã e depois de importar a
            carteira, marcar ocorrências ou mudar apólices, só para os administradores.
          </p>
        </div>
        <div class="actions">
          <button class="btn" type="button" (click)="generate(false)" [disabled]="busy() || !aiEnabled"><vt-icon name="sparkles" [size]="16" /> Gerar agora</button>
          <button class="btn btn--primary" type="button" (click)="generate(true)" [disabled]="busy() || !aiEnabled">
            <vt-icon name="mail" [size]="16" /> {{ busy() ? 'Gerando…' : 'Gerar e enviar' }}
          </button>
        </div>
      </div>
      @if (!aiEnabled) {
        <div class="alert alert--warning" style="margin-bottom: 1rem"><vt-icon name="key" [size]="18" />
          <span>{{ aiTurnedOff() ? 'A IA está desligada pela sua corretora. Para religar: Configurações → Inteligência artificial.'
            : 'A análise da carteira com IA não está no plano da sua corretora. Fale com a Vitta para liberar.' }}</span></div>
      }

      @if (loading()) {
        <div class="card"><div class="skeleton" style="height: 8rem"></div></div>
      } @else if (list().length === 0) {
        <div class="card">
          <vt-empty-state icon="sparkles" title="Nenhuma análise ainda"
            text="A primeira sai na próxima segunda de manhã, ou depois da próxima importação. Se já tem carteira importada, gere agora." />
        </div>
      } @else {
        <div class="layout">
          <nav class="card card--flush history" aria-label="Análises anteriores">
            <ul>
              @for (a of list(); track a.id) {
                <li>
                  <button type="button" [class.active]="selected()?.id === a.id" (click)="open(a.id)">
                    <strong>{{ a.createdAt | date: 'dd/MM/yyyy HH:mm' }}</strong>
                    <span class="muted small">{{ triggerLabels[a.trigger] }} · {{ a.referenceMonth | month }}</span>
                    <span class="small" [class.ok]="a.emailStatus === 'Sent'" [class.warn]="a.emailStatus === 'Failed'">{{ emailLabels[a.emailStatus] }}</span>
                  </button>
                </li>
              }
            </ul>
          </nav>

          @if (selected(); as a) {
            <article class="detail">
              <section class="card">
                <div class="card__header">
                  <h2><vt-icon name="sparkles" [size]="18" /> {{ a.referenceMonth | month }}</h2>
                  <span class="muted small">{{ a.createdAt | date: 'dd/MM/yyyy HH:mm' }} · {{ triggerLabels[a.trigger] }}@if (a.requestedByName) { · por {{ a.requestedByName }} }</span>
                </div>
                @if (a.summary) {
                  @for (p of paragraphs(a.summary); track $index) { <p class="summary">{{ p }}</p> }
                } @else {
                  <div class="alert alert--warning"><vt-icon name="alert" [size]="18" />
                    <span>O comentário da IA não ficou pronto ({{ a.aiError || 'IA indisponível' }}). Os números abaixo estão corretos.</span></div>
                }
                @if (a.highlights.length) {
                  <h3>O que mudou</h3>
                  <ul class="bullets">@for (h of a.highlights; track $index) { <li>{{ h }}</li> }</ul>
                }
                @if (a.attention.length) {
                  <h3 class="attention">Pontos de atenção</h3>
                  <ul class="bullets">@for (h of a.attention; track $index) { <li>{{ h }}</li> }</ul>
                }
                <div class="send">
                  <div class="alert" [class.alert--success]="a.emailStatus === 'Sent'"
                    [class.alert--warning]="a.emailStatus !== 'Sent' && a.emailStatus !== 'NotRequested'">
                    <vt-icon [name]="a.emailStatus === 'Sent' ? 'check' : 'mail'" [size]="18" />
                    <span>
                      <strong>{{ emailLabels[a.emailStatus] }}</strong>
                      @if (a.recipients.length) { para {{ a.recipients.join(', ') }} }
                      @if (a.emailError) { <br />{{ a.emailError }} }
                      @if (a.emailStatus === 'Sent') { <br /><span class="muted small">Não chegou? Veja o spam / lixo eletrônico.</span> }
                    </span>
                  </div>

                  <h3>Enviar esta análise agora</h3>
                  <label class="check">
                    <input type="checkbox" [checked]="toAdmins()" (change)="toAdmins.set($any($event.target).checked)" />
                    <span>Administradores da corretora (usuários com perfil Administrador)</span>
                  </label>
                  <label class="field">
                    Outros e-mails
                    <input type="text" inputmode="email" placeholder="ex.: dono@corretora.com.br, socio@corretora.com.br" [value]="extra()"
                      (input)="extra.set($any($event.target).value)" (keydown.enter)="send(a)" />
                    <span class="hint">Separe por vírgula. Fica lembrado para o próximo envio.</span>
                  </label>
                  <div class="send__actions">
                    @for (u of adminPhones(); track u.id) {
                      <a class="btn" [href]="whatsAppUrl(a, u.phone)" target="_blank" rel="noopener" [title]="'Abre a conversa com ' + u.name + ' com o texto pronto'">
                        <vt-icon name="whatsapp" [size]="16" /> WhatsApp · {{ firstName(u.name) }}
                      </a>
                    }
                    <a class="btn" [class.btn--ghost]="adminPhones().length > 0" [href]="whatsAppUrl(a)" target="_blank" rel="noopener"
                      title="Abre o WhatsApp com o texto pronto; você escolhe o contato">
                      <vt-icon name="whatsapp" [size]="16" /> {{ adminPhones().length ? 'Outro contato' : 'Enviar pelo WhatsApp' }}
                    </a>
                    <button class="btn btn--primary" type="button" (click)="send(a)" [disabled]="sending()">
                      <vt-icon name="mail" [size]="16" /> {{ sending() ? 'Enviando…' : 'Enviar por e-mail' }}
                    </button>
                  </div>
                  @if (adminPhones().length === 0) {
                    <p class="muted small foot">Cadastre o celular dos administradores em <a routerLink="/usuarios">Usuários</a> para o WhatsApp abrir direto na conversa.</p>
                  }
                  @if (a.model) { <p class="muted small foot">IA: {{ a.model }}</p> }
                </div>
              </section>

              @if (a.metrics; as m) {
                @if (m.current; as c) {
                  <section class="card">
                    <div class="card__header"><h2>Números do mês</h2><a class="btn btn--ghost btn--sm" routerLink="/dashboard">Ver Dashboard</a></div>
                    <div class="numbers">
                      @if (c.commission !== null) {
                        <div><span>Comissão</span><strong>{{ c.commission | brl }}</strong>@if (delta(c.commission, m.previous?.commission); as d) { <small [class.up]="d.diff > 0" [class.down]="d.diff < 0">{{ d.text }}</small> }</div>
                      }
                      <div><span>Prêmio</span><strong>{{ c.premium | brl }}</strong>@if (delta(c.premium, m.previous?.premium); as d) { <small [class.up]="d.diff > 0" [class.down]="d.diff < 0">{{ d.text }}</small> }</div>
                      <div><span>Ticket médio</span><strong>{{ c.averageTicket | brl }}</strong>@if (delta(c.averageTicket, m.previous?.averageTicket); as d) { <small>{{ d.text }}</small> }</div>
                      <div><span>Apólices</span><strong>{{ c.policies }}</strong><small>+{{ c.entered }} / −{{ c.left }}</small></div>
                      <div><span>Perda real</span><strong class="down">{{ c.leftLoss }}</strong><small>{{ c.lostCommission | brl }}</small></div>
                      <div><span>Adiamento</span><strong>{{ c.leftDeferred }}</strong><small>{{ c.deferredCommission | brl }}</small></div>
                      <div><span>Sem explicação</span><strong [class.down]="c.leftUnexplained > 0">{{ c.leftUnexplained }}</strong><small>{{ c.unexplainedCommission | brl }}</small></div>
                    </div>
                    @if (m.nextMonth; as n) {
                      @if (n.returning > 0) {
                        <div class="alert" style="margin-top: 1rem"><vt-icon name="trending-up" [size]="18" />
                          <span>{{ n.returning }} adiamento(s) devem voltar em {{ n.month | month }}: receita esperada <strong>{{ n.expected | brl }}</strong>
                            @if (n.projected !== null) { (comissão projetada {{ n.projected | brl }}) }.</span></div>
                      }
                    }
                  </section>

                  <div class="grid2">
                    <section class="card">
                      <h3>5 mais importantes</h3>
                      <ol class="rank">
                        @for (x of m.topClients; track $index) {
                          <li>@if (x.clientId) { <a [routerLink]="['/clientes', x.clientId]">{{ x.name }}</a> } @else { {{ x.name }} } <span>{{ x.value | brl }}</span></li>
                        }
                      </ol>
                    </section>
                    <section class="card">
                      <h3>5 menos importantes</h3>
                      @if (m.bottomClients.length === 0) { <p class="muted small">Poucos clientes para comparar.</p> }
                      <ol class="rank">
                        @for (x of m.bottomClients; track $index) {
                          <li>@if (x.clientId) { <a [routerLink]="['/clientes', x.clientId]">{{ x.name }}</a> } @else { {{ x.name }} } <span>{{ x.value | brl }}</span></li>
                        }
                      </ol>
                    </section>
                    <section class="card">
                      <h3>Concentração por seguradora</h3>
                      <ul class="rank">
                        @for (s of m.byInsurer; track s.label) { <li>{{ s.label }} <span>{{ s.percent | pct }}</span></li> }
                      </ul>
                    </section>
                  </div>
                }
              }
            </article>
          } @else {
            <div class="card"><div class="skeleton" style="height: 12rem"></div></div>
          }
        </div>
      }
    </div>
  `,
  styles: `
    .actions { display: flex; gap: 0.5rem; flex-wrap: wrap; }
    .layout { display: grid; gap: 1rem; grid-template-columns: 260px 1fr; align-items: start; }
    @media (max-width: 900px) { .layout { grid-template-columns: 1fr; } .history { max-height: 220px; overflow: auto; } }
    .history ul { list-style: none; margin: 0; padding: 0.4rem; }
    .history button { width: 100%; text-align: left; display: grid; gap: 0.1rem; padding: 0.6rem 0.7rem; border: 0; border-radius: 8px;
      background: transparent; cursor: pointer; color: inherit; font: inherit; }
    .history button:hover { background: var(--vt-surface-2); }
    .history button.active { background: var(--vt-primary-soft); }
    .ok { color: var(--vt-success); } .warn { color: var(--vt-danger); }
    .detail { display: grid; gap: 1rem; min-width: 0; }
    .card__header h2 { display: flex; gap: 0.5rem; align-items: center; margin: 0; }
    .summary { line-height: 1.55; margin: 0 0 0.7rem; }
    h3 { font-size: 0.95rem; margin: 1rem 0 0.4rem; }
    h3.attention { color: var(--vt-warning); }
    .bullets { margin: 0; padding-left: 1.2rem; display: grid; gap: 0.3rem; }
    .foot { margin: 0.5rem 0 0; }
    .send { display: grid; gap: 0.7rem; margin-top: 1.2rem; padding-top: 1rem; border-top: 1px solid var(--vt-border); }
    .send h3 { margin: 0.4rem 0 0; }
    .check { display: flex; gap: 0.5rem; align-items: center; cursor: pointer; font-size: max(0.9rem, var(--vt-fmin));
      input { width: 18px; height: 18px; accent-color: var(--vt-primary); } }
    .send__actions { display: flex; gap: 0.5rem; justify-content: flex-end; flex-wrap: wrap; }
    .numbers { display: grid; gap: 0.8rem; grid-template-columns: repeat(auto-fill, minmax(150px, 1fr)); }
    .numbers div { display: grid; gap: 0.1rem; }
    .numbers span { color: var(--vt-muted); font-size: max(0.8rem, var(--vt-fmin)); }
    .numbers strong { font-size: 1.2rem; font-variant-numeric: tabular-nums; }
    .numbers small { color: var(--vt-muted); }
    .up { color: var(--vt-success) !important; } .down { color: var(--vt-danger) !important; }
    .grid2 { display: grid; gap: 1rem; grid-template-columns: repeat(auto-fit, minmax(min(100%, 240px), 1fr)); }
    .grid2 h3 { margin-top: 0; }
    .rank { margin: 0; padding-left: 1.2rem; display: grid; gap: 0.35rem; font-size: max(0.9rem, var(--vt-fmin)); }
    ul.rank { padding-left: 0; list-style: none; }
    .rank li { display: flex; justify-content: space-between; gap: 0.5rem; }
    .rank span { font-variant-numeric: tabular-nums; color: var(--vt-muted); white-space: nowrap; }
  `,
})
export class AnalysesPage implements OnInit {
  /** Modulo do plano (a API tambem recusa sem ele). */
  protected readonly aiEnabled = inject(AuthService).hasModule('PortfolioAi');
  protected readonly aiTurnedOff = inject(AuthService).aiTurnedOff;
  private readonly api = inject(PortfolioAnalysesApi);
  private readonly users = inject(UsersApi);
  private readonly toast = inject(ToastService);

  protected readonly triggerLabels = ANALYSIS_TRIGGER_LABELS;
  protected readonly emailLabels = ANALYSIS_EMAIL_LABELS;
  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly list = signal<PortfolioAnalysisListItemDto[]>([]);
  protected readonly selected = signal<PortfolioAnalysisDto | null>(null);
  protected readonly sending = signal(false);
  protected readonly toAdmins = signal(true);
  protected readonly extra = signal(localStorage.getItem(EXTRA_KEY) ?? '');
  /** Administradores ativos com celular: um botão de WhatsApp para cada. */
  protected readonly adminPhones = signal<{ id: string; name: string; phone: string }[]>([]);

  ngOnInit(): void {
    this.users.list().subscribe({
      next: list => this.adminPhones.set(
        list.filter(u => u.role === 'Admin' && u.isActive && u.phone).map(u => ({ id: u.id, name: u.name, phone: u.phone! })),
      ),
      error: () => this.adminPhones.set([]),
    });
    this.api.list().subscribe({
      next: list => {
        this.list.set(list);
        this.loading.set(false);
        if (list.length) this.open(list[0].id);
      },
      error: err => {
        this.loading.set(false);
        this.toast.error(err, 'Não foi possível carregar as análises.');
      },
    });
  }

  protected open(id: string): void {
    if (this.selected()?.id === id) return;
    this.selected.set(null);
    this.api.get(id).subscribe({ next: a => this.selected.set(a), error: err => this.toast.error(err, 'Análise não encontrada.') });
  }

  protected generate(sendEmail: boolean): void {
    this.busy.set(true);
    this.api.generate(sendEmail).subscribe({
      next: a => {
        this.busy.set(false);
        this.list.update(list => [a, ...list]);
        this.selected.set(a);
        this.toast.success(sendEmail ? (a.emailStatus === 'Sent' ? 'Análise enviada aos administradores.' : 'Análise gerada (o e-mail não saiu: veja o aviso).') : 'Análise gerada.');
      },
      error: err => {
        this.busy.set(false);
        this.toast.error(err, 'Não foi possível gerar a análise.');
      },
    });
  }

  /** Envio forçado: administradores e/ou e-mails digitados (ex.: o dono da corretora). */
  protected send(a: PortfolioAnalysisDto): void {
    const extras = this.extra().split(/[,;\s]+/).map(e => e.trim()).filter(Boolean);
    if (!this.toAdmins() && extras.length === 0) {
      this.toast.error('Marque os administradores ou digite pelo menos um e-mail.');
      return;
    }
    localStorage.setItem(EXTRA_KEY, extras.join(', '));
    this.sending.set(true);
    this.api.send(a.id, this.toAdmins(), extras).subscribe({
      next: updated => {
        this.sending.set(false);
        this.selected.set(updated);
        this.list.update(list => list.map(x => (x.id === updated.id ? { ...x, emailStatus: updated.emailStatus } : x)));
        if (updated.emailStatus === 'Sent') this.toast.success(`Enviada para ${updated.recipients.join(', ')}.`);
        else this.toast.error(`${this.emailLabels[updated.emailStatus]}${updated.emailError ? `: ${updated.emailError}` : ''}`);
      },
      error: err => {
        this.sending.set(false);
        this.toast.error(err, 'Não foi possível enviar a análise.');
      },
    });
  }

  /** WhatsApp sem custo: abre o app com o texto pronto e a pessoa escolhe o contato. */
  protected whatsAppUrl(a: PortfolioAnalysisDto, phone?: string): string {
    const lines: string[] = [`*Análise da carteira — ${formatMonth(a.referenceMonth)}*`, ''];
    if (a.summary) lines.push(a.summary, '');
    if (a.highlights.length) lines.push('*O que mudou*', ...a.highlights.map(h => `• ${h}`), '');
    if (a.attention.length) lines.push('*Pontos de atenção*', ...a.attention.map(h => `• ${h}`), '');
    const c = a.metrics?.current;
    if (c) {
      if (c.commission !== null) lines.push(`Comissão: ${money(c.commission)}`);
      lines.push(`Prêmio: ${money(c.premium)} · Ticket médio: ${money(c.averageTicket)}`);
      lines.push(`Apólices: ${c.policies} (+${c.entered} / −${c.left}) · Perda real: ${c.leftLoss} · Adiamento: ${c.leftDeferred}`);
      const n = a.metrics?.nextMonth;
      if (n && n.returning > 0) lines.push(`Volta em ${formatMonth(n.month)}: ${money(n.expected)} (${n.returning} adiamento(s))`);
      lines.push('');
    }
    lines.push(`Ver no Vitta: ${location.origin}/analises`);
    const digits = (phone ?? '').replace(/\D/g, '');
    const to = digits.length === 10 || digits.length === 11 ? `55${digits}` : digits;
    return `https://wa.me/${to}?text=${encodeURIComponent(lines.join('\n'))}`;
  }

  protected firstName(name: string): string {
    return name.split(' ')[0];
  }

  protected paragraphs(text: string): string[] {
    return text.split(/\n+/).map(p => p.trim()).filter(Boolean);
  }

  /** "+R$ 120,00 (+5%)" em relação ao mês anterior. */
  protected delta(current: number | null, previous: number | null | undefined): { diff: number; text: string } | null {
    if (current === null || previous === null || previous === undefined) return null;
    const v = variation(current, previous);
    const money = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' }).format(Math.abs(v.diff));
    const sign = v.diff > 0 ? '+' : v.diff < 0 ? '−' : '';
    return { diff: v.diff, text: `${sign}${money}${v.percent !== null ? ` (${sign}${Math.abs(v.percent).toFixed(1).replace('.', ',')}%)` : ''}` };
  }
}
