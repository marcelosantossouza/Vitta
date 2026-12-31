import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ClientMailSettingsDto, MessageOccasion, problemMessage, SettingsApi } from '@vitta/core';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast.service';

/** Aba "Mensagens aos clientes": e-mails automáticos de aniversário, Natal e Ano Novo (#17). */
@Component({
  selector: 'vt-client-mail-settings',
  imports: [Icon, RouterLink, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card block">
      <div class="card__header">
        <h2><vt-icon name="mail" [size]="18" /> E-mails automáticos aos clientes</h2>
        @if (data(); as d) {
          @if (d.birthdayEnabled || d.christmasEnabled || d.newYearEnabled) { <span class="badge badge--success">Ligado</span> } @else { <span class="badge">Desligado</span> }
        }
      </div>
      <p class="muted small intro">
        O Vitta manda sozinho, em nome da corretora. Cada cliente recebe <strong>uma mensagem por ocasião</strong>: quem você já parabenizou
        pelo WhatsApp não recebe o e-mail. Quem pediu para não receber mensagens e quem tem ocorrência de falecimento ficam de fora.
      </p>

      @if (!data()) {
        @for (i of [1, 2, 3]; track i) { <div class="skeleton" style="height: 2.6rem"></div> }
      } @else {
        @let d = data()!;
        @if (!d.ready) {
          <div class="alert alert--warning"><vt-icon name="alert" [size]="18" />
            <span>O envio de e-mails ainda não está disponível no servidor. Você pode deixar tudo pronto; os envios começam quando ele for ativado.</span></div>
        }
        <p class="reach"><strong>{{ d.clientsWithEmail }}</strong> de {{ d.clients }} clientes podem receber (têm e-mail no cadastro).
          @if (d.sentLast30Days > 0) { <span class="muted">{{ d.sentLast30Days }} enviado(s) nos últimos 30 dias.</span> }</p>

        <div class="occasion">
          <label class="switch"><input type="checkbox" [checked]="birthday()" (change)="birthday.set($any($event.target).checked)" /> <span>Aniversário</span></label>
          <p class="hint">Sai no dia. O texto é o mesmo do WhatsApp@if (d.birthdayMessage) {: “{{ d.birthdayMessage }}”} @else { (os textos do Vitta, que variam)}.
            Para mudar: <a routerLink="/redes">Redes sociais e WhatsApp</a>, em “Lista de clientes no WhatsApp”.</p>
          <button class="btn btn--sm" type="button" (click)="test('Birthday')" [disabled]="testing() || !d.ready">Mandar um teste para mim</button>
        </div>

        <div class="occasion">
          <label class="switch"><input type="checkbox" [checked]="christmas()" (change)="christmas.set($any($event.target).checked)" /> <span>Natal</span></label>
          <p class="hint">Sai em 24 de dezembro; se a carteira for grande, termina no dia 25.</p>
          <label class="field">Mensagem
            <textarea rows="5" maxlength="700" [value]="christmasText()" (input)="christmasText.set($any($event.target).value)"></textarea></label>
          <button class="btn btn--sm" type="button" (click)="test('Christmas')" [disabled]="testing() || !d.ready">Mandar um teste para mim</button>
        </div>

        <div class="occasion">
          <label class="switch"><input type="checkbox" [checked]="newYear()" (change)="newYear.set($any($event.target).checked)" /> <span>Ano Novo</span></label>
          <p class="hint">Sai em 31 de dezembro; se a carteira for grande, termina em 1º de janeiro.</p>
          <label class="field">Mensagem
            <textarea rows="5" maxlength="700" [value]="newYearText()" (input)="newYearText.set($any($event.target).value)"></textarea></label>
          <button class="btn btn--sm" type="button" (click)="test('NewYear')" [disabled]="testing() || !d.ready">Mandar um teste para mim</button>
        </div>

        <p class="hint">Use {{ '{' }}nome{{ '}' }} e {{ '{' }}corretora{{ '}' }} no texto. Deixe vazio para voltar à mensagem do Vitta. O teste usa a mensagem já salva.
          Quando o cliente responde, a resposta vai para o endereço “Responder para” da aba E-mails da equipe.</p>

        <label class="field time">A partir de que horas (Brasília)
          <input type="time" min="06:00" max="20:00" [value]="sendAt()" (input)="sendAt.set($any($event.target).value)" /></label>

        @if (d.failures.length > 0) {
          <div class="alert alert--warning"><vt-icon name="alert" [size]="18" />
            <div><strong>E-mails recusados</strong>: confira o endereço no cadastro.
              <ul>@for (f of d.failures; track f.clientId + f.at) { <li><a [routerLink]="['/clientes', f.clientId]">{{ f.name }}</a> ({{ f.email || 'sem e-mail' }}), {{ f.at | date: 'dd/MM' }}</li> }</ul>
            </div></div>
        }
        @if (error(); as message) { <div class="alert alert--danger"><vt-icon name="alert" [size]="18" /><span>{{ message }}</span></div> }
        <div class="form-actions">
          <button class="btn btn--primary" type="button" (click)="save()" [disabled]="saving()"><vt-icon name="check" [size]="16" /> {{ saving() ? 'Salvando…' : 'Salvar' }}</button>
        </div>
      }
    </section>
  `,
  styles: `
    .block { display: flex; flex-direction: column; gap: 1rem; max-width: 720px; }
    .block h2 { display: flex; align-items: center; gap: 0.5rem; margin: 0; }
    .intro { margin: -0.25rem 0 0; }
    .reach { margin: 0; }
    .occasion { display: grid; gap: 0.6rem; border-top: 1px solid var(--vt-border); padding-top: 1rem; .hint { margin: 0; overflow-wrap: anywhere; } .btn { justify-self: start; } }
    .switch { display: flex; align-items: center; gap: 0.6rem; font-weight: 600; cursor: pointer; input { width: 20px; height: 20px; accent-color: var(--vt-primary); } }
    .time input { max-width: 160px; }
    p.hint { margin: 0; }
    ul { margin: 0.3rem 0 0; padding-left: 1.1rem; }
    .form-actions { display: flex; justify-content: flex-end; }
  `,
})
export class ClientMailSettings {
  private readonly api = inject(SettingsApi);
  private readonly toast = inject(ToastService);

  protected readonly data = signal<ClientMailSettingsDto | null>(null);
  protected readonly birthday = signal(false);
  protected readonly christmas = signal(false);
  protected readonly newYear = signal(false);
  protected readonly christmasText = signal('');
  protected readonly newYearText = signal('');
  protected readonly sendAt = signal('09:00');
  protected readonly saving = signal(false);
  protected readonly testing = signal(false);
  protected readonly error = signal<string | null>(null);

  constructor() {
    this.load();
  }

  private load(): void {
    this.api.getClientMails().subscribe({
      next: d => {
        this.data.set(d);
        this.birthday.set(d.birthdayEnabled);
        this.christmas.set(d.christmasEnabled);
        this.newYear.set(d.newYearEnabled);
        this.christmasText.set(d.christmasMessage);
        this.newYearText.set(d.newYearMessage);
        this.sendAt.set(d.sendAt);
      },
      error: err => this.toast.error(err, 'Não foi possível carregar as mensagens.'),
    });
  }

  protected save(): void {
    const d = this.data()!;
    const starting = (this.birthday() && !d.birthdayEnabled) || (this.christmas() && !d.christmasEnabled) || (this.newYear() && !d.newYearEnabled);
    if (starting && !confirm(`Ligar os e-mails automáticos? ${d.clientsWithEmail} cliente(s) podem receber. Se hoje for um dos dias, os envios já começam hoje.`)) {
      return;
    }
    this.saving.set(true);
    this.error.set(null);
    this.api.saveClientMails({
      birthdayEnabled: this.birthday(), christmasEnabled: this.christmas(), newYearEnabled: this.newYear(),
      christmasMessage: this.christmasText(), newYearMessage: this.newYearText(), sendAt: this.sendAt(),
    }).subscribe({
      next: () => { this.saving.set(false); this.toast.success('Mensagens salvas.'); this.load(); },
      error: err => { this.saving.set(false); this.error.set(problemMessage(err)); },
    });
  }

  protected test(occasion: MessageOccasion): void {
    this.testing.set(true);
    this.api.testClientMail(occasion).subscribe({
      next: to => { this.testing.set(false); this.toast.success(`Teste enviado para ${to}.`); },
      error: err => { this.testing.set(false); this.toast.error(err); },
    });
  }
}
