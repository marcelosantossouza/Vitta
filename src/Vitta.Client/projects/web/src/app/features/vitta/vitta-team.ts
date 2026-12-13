import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { AnnouncementDto, AUDIT_ACTION_LABELS, AuditEntryDto, PlatformApi, problemMessage, TeamMemberDto } from '@vitta/core';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast.service';
import { ago, dateTime, generatePassword } from './vitta-shared';

/** Equipe Vitta: quem entra na area da Vitta (superadmins). */
@Component({
  selector: 'vt-vitta-team',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page">
      <div class="page-header"><div><h1>Equipe Vitta</h1><p class="subtitle">Quem cuida das corretoras. Não vê os dados delas, a não ser entrando como suporte (auditado).</p></div>
        <button class="btn btn--primary" type="button" (click)="openInvite()"><vt-icon name="user-plus" [size]="18" /> Adicionar pessoa</button></div>

      @if (issued(); as i) {
        <div class="alert alert--success"><vt-icon name="check" [size]="18" />
          <div>Acesso de <strong>{{ i.name }}</strong>: login {{ i.email }} · senha provisória <span class="mono">{{ i.password }}</span>
            <p class="small">A pessoa troca no primeiro acesso. Esta senha não será mostrada de novo.</p>
            <button class="btn btn--sm" type="button" (click)="issued.set(null)">Fechar</button></div></div>
      }

      <section class="card card--flush sections">
        <div class="table-wrap">
          <table class="responsive">
            <thead><tr><th>Nome</th><th>Último acesso</th><th>Situação</th><th></th></tr></thead>
            <tbody>
              @for (m of team(); track m.id) {
                <tr [class.inactive]="!m.isActive">
                  <td data-label="Nome"><strong>{{ m.name }}</strong> @if (m.isMe) { <span class="badge">Você</span> }<br /><small class="muted">{{ m.email }}</small></td>
                  <td data-label="Último acesso">{{ ago(m.lastLoginAt) }}@if (m.mustChangePassword) { <br /><small class="muted">senha provisória</small> }</td>
                  <td data-label="Situação">@if (m.isActive) { <span class="badge badge--success">Ativa</span> } @else { <span class="badge">Inativa</span> }</td>
                  <td class="actions">
                    @if (!m.isMe) {
                      <button class="btn btn--sm btn--ghost" type="button" (click)="reset(m)"><vt-icon name="key" [size]="14" /> Nova senha</button>
                      <button class="btn btn--sm btn--ghost" type="button" (click)="toggle(m)">{{ m.isActive ? 'Desativar' : 'Reativar' }}</button>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </section>
    </div>

    @if (inviting()) {
      <div class="dialog-backdrop" (click)="inviting.set(false)">
        <form class="dialog" (submit)="$event.preventDefault(); invite()" (click)="$event.stopPropagation()" novalidate>
          <div class="dialog__header"><h2>Adicionar à equipe Vitta</h2>
            <button class="btn btn--ghost btn--icon" type="button" (click)="inviting.set(false)" aria-label="Fechar"><vt-icon name="x" /></button></div>
          <div class="form-grid">
            <label class="field span-all">Nome <input [value]="name()" (input)="name.set($any($event.target).value)" maxlength="150" /></label>
            <label class="field span-all">E-mail (login) <input type="email" [value]="email()" (input)="email.set($any($event.target).value)" maxlength="200" /></label>
          </div>
          <p class="muted small">Uma senha provisória é gerada e mostrada depois de salvar.</p>
          @if (error(); as e) { <div class="alert alert--danger"><vt-icon name="alert" [size]="18" /><span>{{ e }}</span></div> }
          <div class="form-actions"><button class="btn" type="button" (click)="inviting.set(false)">Cancelar</button>
            <button class="btn btn--primary" type="submit" [disabled]="busy()">{{ busy() ? 'Salvando…' : 'Adicionar' }}</button></div>
        </form>
      </div>
    }
  `,
  styleUrl: './vitta-styles.scss',
})
export class VittaTeam {
  private readonly api = inject(PlatformApi);
  private readonly toast = inject(ToastService);
  protected readonly team = signal<TeamMemberDto[]>([]);
  protected readonly inviting = signal(false);
  protected readonly name = signal('');
  protected readonly email = signal('');
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly issued = signal<{ name: string; email: string; password: string } | null>(null);
  protected readonly ago = ago;

  constructor() {
    this.load();
  }

  private load(): void {
    this.api.team().subscribe({ next: t => this.team.set(t), error: err => this.toast.error(err, 'Não foi possível carregar a equipe.') });
  }

  protected openInvite(): void {
    this.name.set('');
    this.email.set('');
    this.error.set(null);
    this.inviting.set(true);
  }

  protected invite(): void {
    const password = generatePassword();
    this.busy.set(true);
    this.api.invite({ name: this.name().trim(), email: this.email().trim(), temporaryPassword: password }).subscribe({
      next: () => {
        this.busy.set(false);
        this.inviting.set(false);
        this.issued.set({ name: this.name().trim(), email: this.email().trim().toLowerCase(), password });
        this.load();
      },
      error: err => { this.busy.set(false); this.error.set(problemMessage(err, 'Não foi possível adicionar.')); },
    });
  }

  protected reset(m: TeamMemberDto): void {
    if (!confirm(`Gerar uma senha provisória para ${m.name}?`)) return;
    const password = generatePassword();
    this.api.resetTeamPassword(m.id, password).subscribe({
      next: () => this.issued.set({ name: m.name, email: m.email, password }),
      error: err => this.toast.error(err, 'Não foi possível redefinir a senha.'),
    });
  }

  protected toggle(m: TeamMemberDto): void {
    if (m.isActive && !confirm(`Desativar ${m.name}?`)) return;
    this.api.setTeamActive(m.id, !m.isActive).subscribe({
      next: () => { this.toast.success(m.isActive ? 'Desativada.' : 'Reativada.'); this.load(); },
      error: err => this.toast.error(err, 'Não foi possível alterar.'),
    });
  }
}

/** Comunicados: aviso no sistema das corretoras e/ou e-mail aos administradores. */
@Component({
  selector: 'vt-vitta-announcements',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page">
      <div class="page-header"><div><h1>Comunicados</h1><p class="subtitle">Avise todas as corretoras: faixa no topo do sistema e/ou e-mail para os administradores.</p></div></div>
      <div class="grid-2">
        <form class="card block" (submit)="$event.preventDefault(); publish()" novalidate>
          <h2><vt-icon name="megaphone" [size]="18" /> Novo comunicado</h2>
          <label class="field">Título <input [value]="title()" (input)="title.set($any($event.target).value)" maxlength="120" placeholder="Ex.: Manutenção no domingo às 7h" /></label>
          <label class="field">Mensagem <textarea rows="5" [value]="body()" (input)="body.set($any($event.target).value)" maxlength="5000"></textarea></label>
          <label class="check"><input type="checkbox" [checked]="showInApp()" (change)="showInApp.set($any($event.target).checked)" /> Mostrar no topo do sistema</label>
          @if (showInApp()) {
            <label class="field">Mostrar até (opcional) <input type="date" [value]="until()" (input)="until.set($any($event.target).value)" /></label>
          }
          <label class="check"><input type="checkbox" [checked]="sendEmail()" (change)="sendEmail.set($any($event.target).checked)" /> Enviar por e-mail aos administradores das corretoras</label>
          @if (error(); as e) { <div class="alert alert--danger"><vt-icon name="alert" [size]="18" /><span>{{ e }}</span></div> }
          <div class="form-actions"><button class="btn btn--primary" type="submit" [disabled]="busy()">{{ busy() ? 'Publicando…' : 'Publicar' }}</button></div>
        </form>

        <section class="card block">
          <h2><vt-icon name="clock" [size]="18" /> Publicados</h2>
          <ul class="list">
            @for (a of list(); track a.id) {
              <li>
                <span class="grow"><strong>{{ a.title }}</strong><br /><small class="muted">{{ dateTime(a.createdAt) }} · {{ a.createdBy }}
                  @if (a.emailsSent) { · {{ a.emailsSent }} e-mail(s) }</small></span>
                @if (a.visible) {
                  <span class="badge badge--success">No ar</span>
                  <button class="btn btn--sm btn--ghost" type="button" (click)="hide(a)">Retirar</button>
                } @else { <span class="badge">Fora do ar</span> }
              </li>
            } @empty { <li class="muted small">Nenhum comunicado ainda.</li> }
          </ul>
        </section>
      </div>
    </div>
  `,
  styleUrl: './vitta-styles.scss',
})
export class VittaAnnouncements {
  private readonly api = inject(PlatformApi);
  private readonly toast = inject(ToastService);
  protected readonly list = signal<AnnouncementDto[]>([]);
  protected readonly title = signal('');
  protected readonly body = signal('');
  protected readonly showInApp = signal(true);
  protected readonly until = signal('');
  protected readonly sendEmail = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly dateTime = dateTime;

  constructor() {
    this.load();
  }

  private load(): void {
    this.api.announcements().subscribe({ next: l => this.list.set(l), error: err => this.toast.error(err, 'Não foi possível carregar.') });
  }

  protected publish(): void {
    if (!this.title().trim() || !this.body().trim()) {
      this.error.set('Preencha o título e a mensagem.');
      return;
    }
    if (!this.showInApp() && !this.sendEmail()) {
      this.error.set('Escolha mostrar no sistema, enviar por e-mail ou os dois.');
      return;
    }
    if (this.sendEmail() && !confirm('Enviar este comunicado por e-mail para os administradores de todas as corretoras?')) return;
    this.error.set(null);
    this.busy.set(true);
    const until = this.showInApp() && this.until() ? new Date(`${this.until()}T23:59:59-03:00`).toISOString() : null;
    this.api.announce({ title: this.title().trim(), body: this.body().trim(), showInApp: this.showInApp(), showUntil: until, sendEmail: this.sendEmail() }).subscribe({
      next: a => {
        this.busy.set(false);
        this.toast.success(a.emailsSent ? `Publicado e enviado para ${a.emailsSent} administrador(es).` : 'Comunicado publicado.');
        this.title.set(''); this.body.set(''); this.until.set(''); this.sendEmail.set(false);
        this.load();
      },
      error: err => { this.busy.set(false); this.error.set(problemMessage(err, 'Não foi possível publicar.')); },
    });
  }

  protected hide(a: AnnouncementDto): void {
    this.api.hideAnnouncement(a.id).subscribe({ next: () => this.load(), error: err => this.toast.error(err, 'Não foi possível retirar.') });
  }
}

/** Auditoria: tudo que a equipe da Vitta fez (inclusive entradas como suporte). */
@Component({
  selector: 'vt-vitta-audit',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page">
      <div class="page-header"><div><h1>Auditoria</h1><p class="subtitle">O que a equipe da Vitta fez, quando e em qual corretora. Últimos 200 registros.</p></div>
        <button class="btn" type="button" (click)="load()"><vt-icon name="refresh" [size]="16" /> Atualizar</button></div>
      <section class="card card--flush">
        <div class="table-wrap">
          <table class="responsive">
            <thead><tr><th>Quando</th><th>Quem</th><th>O quê</th><th>Corretora</th><th>Detalhe</th></tr></thead>
            <tbody>
              @for (a of list(); track a.id) {
                <tr [class.support]="a.action.startsWith('support.')">
                  <td data-label="Quando" class="nowrap">{{ dateTime(a.at) }}</td>
                  <td data-label="Quem">{{ a.actorEmail }}</td>
                  <td data-label="O quê"><strong>{{ labels[a.action] || a.action }}</strong></td>
                  <td data-label="Corretora">{{ a.tenantName || '—' }}</td>
                  <td data-label="Detalhe" class="small">{{ a.details || '' }}</td>
                </tr>
              } @empty { <tr><td colspan="5" class="muted">Nada registrado ainda.</td></tr> }
            </tbody>
          </table>
        </div>
      </section>
    </div>
  `,
  styleUrl: './vitta-styles.scss',
  styles: `tr.support td { background: var(--vt-warning-soft); }`,
})
export class VittaAudit {
  private readonly api = inject(PlatformApi);
  private readonly toast = inject(ToastService);
  protected readonly list = signal<AuditEntryDto[]>([]);
  protected readonly labels = AUDIT_ACTION_LABELS;
  protected readonly dateTime = dateTime;

  constructor() {
    this.load();
  }

  protected load(): void {
    this.api.audit().subscribe({ next: l => this.list.set(l), error: err => this.toast.error(err, 'Não foi possível carregar a auditoria.') });
  }
}
