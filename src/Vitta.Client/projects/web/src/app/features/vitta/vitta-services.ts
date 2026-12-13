import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { PlatformApi, PlatformEmailDto, PlatformSocialDto, problemMessage } from '@vitta/core';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast.service';
import { num } from './vitta-shared';

/** E-mail (SMTP) da plataforma: status do .env, nome do remetente e teste. */
@Component({
  selector: 'vt-vitta-email',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page">
      <div class="page-header"><div><h1>E-mail da plataforma</h1>
        <p class="subtitle">Resumos, análises e comunicados saem por esta conta. Cada destinatário recebe o próprio e-mail.</p></div></div>
      @if (data(); as d) {
        <div class="grid-2">
          <section class="card block">
            <h2><vt-icon name="mail" [size]="18" /> Servidor (SMTP)</h2>
            @if (d.configured) { <span><span class="badge badge--success">Configurado</span></span> }
            @else {
              <div class="alert alert--warning"><vt-icon name="alert" [size]="18" />
                <span>Sem SMTP no .env do servidor: SMTP_HOST, SMTP_PORT, SMTP_USERNAME, SMTP_PASSWORD e SMTP_FROM (Gmail: senha de app).</span></div>
            }
            <dl class="facts">
              <div><dt>Servidor</dt><dd class="mono">{{ d.host || '—' }}:{{ d.port }}</dd></div>
              <div><dt>Usuário</dt><dd class="mono">{{ d.username || '—' }}</dd></div>
              <div><dt>Remetente</dt><dd class="mono">{{ d.from || '—' }}</dd></div>
              <div><dt>Segurança</dt><dd>{{ d.ssl ? 'TLS' : 'Sem TLS' }}</dd></div>
              <div><dt>Enviados neste mês</dt><dd>{{ num(d.sentThisMonth) }}</dd></div>
              <div><dt>Links dos e-mails</dt><dd class="mono">{{ d.appUrl || '—' }}</dd></div>
            </dl>
            <p class="muted small"><vt-icon name="shield" [size]="13" /> A senha fica só no .env; nunca aparece aqui nem no banco.</p>
          </section>

          <section class="card block">
            <h2><vt-icon name="edit" [size]="18" /> Nome do remetente</h2>
            <label class="field">
              Nome que aparece na caixa de entrada
              <input [value]="fromName()" (input)="fromName.set($any($event.target).value)" maxlength="80" [placeholder]="d.fromName" />
              <span class="hint">Vazio = "{{ d.fromName }}". As respostas vão para o e-mail que cada corretora definir nas Configurações dela.</span>
            </label>
            <div class="form-actions"><button class="btn btn--primary" type="button" (click)="save()" [disabled]="saving()">{{ saving() ? 'Salvando…' : 'Salvar' }}</button></div>

            <h2 class="mt"><vt-icon name="check" [size]="18" /> Enviar um teste</h2>
            <div class="row">
              <input type="email" [value]="to()" (input)="to.set($any($event.target).value)" placeholder="voce@exemplo.com" />
              <button class="btn" type="button" (click)="sendTest()" [disabled]="sending() || !d.configured">{{ sending() ? 'Enviando…' : 'Enviar teste' }}</button>
            </div>
          </section>
        </div>
      } @else { <div class="card skeleton" style="height: 12rem"></div> }
    </div>
  `,
  styleUrl: './vitta-styles.scss',
  styles: `.row { display: flex; gap: 0.5rem; flex-wrap: wrap; input { flex: 1; min-width: 12rem; } } .mt { margin-top: 0.6rem !important; }`,
})
export class VittaEmail {
  private readonly api = inject(PlatformApi);
  private readonly toast = inject(ToastService);
  protected readonly data = signal<PlatformEmailDto | null>(null);
  protected readonly fromName = signal('');
  protected readonly to = signal('');
  protected readonly saving = signal(false);
  protected readonly sending = signal(false);
  protected readonly num = num;

  constructor() {
    this.api.email().subscribe({
      next: d => { this.data.set(d); this.fromName.set(d.fromNameOverride ?? ''); },
      error: err => this.toast.error(err, 'Não foi possível carregar o e-mail.'),
    });
  }

  protected save(): void {
    this.saving.set(true);
    this.api.saveEmail(this.fromName().trim() || null).subscribe({
      next: () => { this.saving.set(false); this.toast.success('Nome do remetente salvo.'); },
      error: err => { this.saving.set(false); this.toast.error(problemMessage(err, 'Não foi possível salvar.')); },
    });
  }

  protected sendTest(): void {
    if (!this.to().trim()) return;
    this.sending.set(true);
    this.api.testEmail(this.to().trim()).subscribe({
      next: () => { this.sending.set(false); this.toast.success('E-mail de teste enviado. Confira a caixa de entrada (e o spam).'); },
      error: err => { this.sending.set(false); this.toast.error(problemMessage(err, 'Não foi possível enviar.')); },
    });
  }
}

/** Redes sociais: status dos apps Meta e Google (.env), modo simulado e contas conectadas. */
@Component({
  selector: 'vt-vitta-social',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page">
      <div class="page-header"><div><h1>Redes sociais</h1>
        <p class="subtitle">Apps da Vitta na Meta (Instagram/Facebook) e no Google (Perfil da Empresa). As corretoras só conectam as contas delas.</p></div></div>
      @if (data(); as d) {
        <div class="grid-2">
          <section class="card block">
            <h2><vt-icon name="settings" [size]="18" /> Situação</h2>
            <ul class="list">
              <li><span class="grow">App da Meta</span>@if (d.metaConfigured) { <span class="badge badge--success">Chaves no .env</span> } @else { <span class="badge badge--warning">Falta META_APP_ID / META_APP_SECRET</span> }</li>
              <li><span class="grow">App do Google</span>@if (d.googleConfigured) { <span class="badge badge--success">Chaves no .env</span> } @else { <span class="badge badge--warning">Falta GOOGLE_CLIENT_ID / SECRET</span> }</li>
              <li><span class="grow">Cifra dos tokens</span>@if (d.tokenKey) { <span class="badge badge--success">SOCIAL_TOKEN_KEY ok</span> } @else { <span class="badge badge--warning">Falta SOCIAL_TOKEN_KEY</span> }</li>
              <li><span class="grow">Endereço público</span>@if (d.publicUrl) { <span class="badge badge--success mono">{{ d.publicBaseUrl }}</span> } @else { <span class="badge badge--warning">Sem endereço público</span> }</li>
              <li><span class="grow">Banco de fotos</span>@if (d.photosConfigured) { <span class="badge badge--success">Ligado · {{ d.photosProvider ?? 'Pixabay' }}</span> } @else { <span class="badge">Desligado (PIXABAY_API_KEY no .env)</span> }</li>
            </ul>
            <dl class="facts">
              <div><dt>Retorno Meta (cadastre no app)</dt><dd class="mono small">{{ d.callbackMeta }}</dd></div>
              <div><dt>Retorno Google</dt><dd class="mono small">{{ d.callbackGoogle }}</dd></div>
            </dl>
            <p class="muted small">Contas conectadas:
              @for (e of accounts(d); track e[0]) { <span class="badge">{{ e[0] }}: {{ e[1] }}</span> } @empty { nenhuma }</p>
          </section>

          <section class="card block">
            <h2><vt-icon name="megaphone" [size]="18" /> Publicação</h2>
            <label class="field">
              Modo
              <select (change)="simulated.set(parseSim($any($event.target).value))">
                <option value="" [selected]="simulated() === null">Como no .env ({{ d.configDryRun ? 'simulado' : 'real' }})</option>
                <option value="true" [selected]="simulated() === true">Simulado (nada sai de verdade)</option>
                <option value="false" [selected]="simulated() === false">Real (publica nas redes)</option>
              </select>
              <span class="hint">Agora: <strong>{{ d.simulated ? 'simulado' : 'real' }}</strong>. Use o simulado para demonstrar sem publicar.</span>
            </label>
            <label class="field">
              App da Meta
              <select (change)="metaMode.set($any($event.target).value || null)">
                <option value="" [selected]="!metaMode()">Não informado</option>
                <option value="development" [selected]="metaMode() === 'development'">Em desenvolvimento (só contas de teste)</option>
                <option value="live" [selected]="metaMode() === 'live'">Publicado (aprovado pela Meta)</option>
              </select>
            </label>
            <label class="field">
              Anotações da equipe
              <textarea rows="3" [value]="notes()" (input)="notes.set($any($event.target).value)" maxlength="2000"
                placeholder="Ex.: revisão da Meta enviada em 10/12; aguardando permissão instagram_content_publish."></textarea>
            </label>
            <div class="form-actions"><button class="btn btn--primary" type="button" (click)="save()" [disabled]="saving()">{{ saving() ? 'Salvando…' : 'Salvar' }}</button></div>
          </section>
        </div>
      } @else { <div class="card skeleton" style="height: 12rem"></div> }
    </div>
  `,
  styleUrl: './vitta-styles.scss',
})
export class VittaSocial {
  private readonly api = inject(PlatformApi);
  private readonly toast = inject(ToastService);
  protected readonly data = signal<PlatformSocialDto | null>(null);
  protected readonly simulated = signal<boolean | null>(null);
  protected readonly metaMode = signal<string | null>(null);
  protected readonly notes = signal('');
  protected readonly saving = signal(false);

  constructor() {
    this.load();
  }

  private load(): void {
    this.api.social().subscribe({
      next: d => { this.data.set(d); this.simulated.set(d.simulatedOverride); this.metaMode.set(d.metaAppMode); this.notes.set(d.notes ?? ''); },
      error: err => this.toast.error(err, 'Não foi possível carregar as redes sociais.'),
    });
  }

  protected parseSim(v: string): boolean | null {
    return v === '' ? null : v === 'true';
  }

  protected accounts(d: PlatformSocialDto): [string, number][] {
    return Object.entries(d.connectedAccounts);
  }

  protected save(): void {
    this.saving.set(true);
    this.api.saveSocial({ simulated: this.simulated(), metaAppMode: this.metaMode(), notes: this.notes().trim() || null }).subscribe({
      next: () => { this.saving.set(false); this.toast.success('Redes sociais salvas.'); this.load(); },
      error: err => { this.saving.set(false); this.toast.error(problemMessage(err, 'Não foi possível salvar.')); },
    });
  }
}
