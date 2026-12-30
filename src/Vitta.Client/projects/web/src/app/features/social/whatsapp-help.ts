import { ChangeDetectionStrategy, Component, effect, inject, input, output, signal } from '@angular/core';
import { SocialApi, problemMessage } from '@vitta/core';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast.service';

/**
 * Como montar a lista de clientes no WhatsApp sem que um veja o outro (#25), e a mensagem padrão de aniversário.
 * Não depende do Vitta: é a lista de transmissão (ou o canal) do próprio WhatsApp do corretor.
 */
@Component({
  selector: 'vt-whatsapp-help',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card wa-help">
      <button type="button" class="head" (click)="open.set(!open())" [attr.aria-expanded]="open()">
        <vt-icon name="whatsapp" [size]="20" />
        <span><strong>Lista de clientes no WhatsApp</strong><small>Mande para todos de uma vez sem que um cliente veja o outro</small></span>
        <vt-icon name="chevron-down" [size]="18" [class.rot]="open()" />
      </button>
      @if (open()) {
        <div class="body">
          <p>Use a <strong>lista de transmissão</strong> do WhatsApp. Ela é diferente de um grupo: cada cliente recebe a mensagem
            como uma conversa só com você, não vê quem mais está na lista e, se responder, responde só para você.</p>
          <div class="tabs" role="tablist">
            @for (t of tabs; track t.key) {
              <button type="button" role="tab" [class.active]="tab() === t.key" [attr.aria-selected]="tab() === t.key" (click)="tab.set(t.key)">{{ t.label }}</button>
            }
          </div>
          @switch (tab()) {
            @case ('android') {
              <ol>
                <li>Salve os clientes nos contatos do celular. <strong>Só recebe quem também salvou o seu número.</strong></li>
                <li>No WhatsApp, toque nos <strong>três pontinhos ⋮</strong> no canto de cima e em <strong>Nova transmissão</strong>.</li>
                <li>Marque os clientes e toque em <strong>✓</strong>. Dê um nome à lista, por exemplo <em>Clientes</em>.</li>
                <li>No Vitta, toque em <strong>Enviar no WhatsApp</strong> e escolha a lista na tela do WhatsApp.</li>
              </ol>
            }
            @case ('iphone') {
              <ol>
                <li>Salve os clientes nos contatos do iPhone. <strong>Só recebe quem também salvou o seu número.</strong></li>
                <li>No WhatsApp, na aba <strong>Conversas</strong>, toque em <strong>Listas de transmissão</strong> (ou em <strong>⋯</strong> e depois em Listas de transmissão) e em <strong>Nova lista</strong>.</li>
                <li>Escolha os clientes e toque em <strong>Criar</strong>.</li>
                <li>No Vitta, toque em <strong>Enviar no WhatsApp</strong> e escolha a lista na tela do WhatsApp.</li>
              </ol>
            }
            @case ('canal') {
              <ol>
                <li>No WhatsApp, abra a aba <strong>Atualizações</strong>, toque em <strong>+</strong> e em <strong>Novo canal</strong>.</li>
                <li>Use o nome e o logo da corretora. Mande o link do canal para os clientes seguirem.</li>
                <li>Quem segue não vê os outros seguidores nem o seu número. Bom para os posts; para aniversário use a conversa da pessoa.</li>
              </ol>
            }
          }
          <ul class="tips small">
            <li><vt-icon name="info" [size]="13" /><span>A lista tem limite de contatos (hoje, 256). Com mais clientes, crie duas listas.</span></li>
            <li><vt-icon name="info" [size]="13" /><span>Se a lista não aparecer na hora de escolher, salve a imagem e envie de dentro da própria lista.</span></li>
            <li><vt-icon name="alert" [size]="13" /><span>Evite <strong>grupo comum</strong>: nele todos veem o nome e o número de todos.</span></li>
            <li><vt-icon name="info" [size]="13" /><span>Os nomes dos menus podem mudar um pouco conforme a versão do WhatsApp.</span></li>
          </ul>

          @if (isAdmin()) {
            <div class="msg">
              <label class="field">Mensagem padrão de aniversário
                <textarea rows="4" maxlength="700" [value]="draft()" (input)="draft.set($any($event.target).value)"></textarea>
                <span class="hint">Use {{ '{' }}nome{{ '}' }}, {{ '{' }}corretora{{ '}' }} e {{ '{' }}idade{{ '}' }}. Deixe vazio para voltar à mensagem do Vitta.</span>
              </label>
              <button class="btn btn--sm" type="button" [disabled]="saving() || draft() === message()" (click)="save()">{{ saving() ? 'Salvando…' : 'Salvar mensagem' }}</button>
            </div>
          }
        </div>
      }
    </section>
  `,
  styles: `
    .wa-help { padding: 0; }
    .head { width: 100%; display: flex; align-items: center; gap: 0.75rem; padding: 0.9rem 1.1rem; background: none; border: 0; cursor: pointer;
      text-align: left; font: inherit; color: inherit;
      > vt-icon:first-child { color: #15803d; }
      span { flex: 1; display: grid; small { color: var(--vt-muted); font-size: max(0.85rem, var(--vt-fmin)); } }
      .rot { transform: rotate(180deg); } }
    .body { padding: 0 1.1rem 1.1rem; display: grid; gap: 0.7rem; p { margin: 0; } }
    ol { margin: 0; padding-left: 1.25rem; display: grid; gap: 0.4rem; }
    .tips { list-style: none; margin: 0; padding: 0; display: grid; gap: 0.3rem; color: var(--vt-muted);
      li { display: flex; gap: 0.4rem; align-items: flex-start; } vt-icon { margin-top: 2px; flex-shrink: 0; } }
    .msg { display: grid; gap: 0.4rem; border-top: 1px solid var(--vt-border); padding-top: 0.8rem; .btn { justify-self: start; } }
  `,
})
export class WhatsAppHelp {
  private readonly api = inject(SocialApi);
  private readonly toast = inject(ToastService);

  readonly message = input<string>('');
  readonly isAdmin = input(false);
  readonly saved = output<void>();

  protected readonly open = signal(false);
  protected readonly tab = signal<'android' | 'iphone' | 'canal'>(/iPhone|iPad/.test(navigator.userAgent) ? 'iphone' : 'android');
  protected readonly tabs = [
    { key: 'android' as const, label: 'Android' }, { key: 'iphone' as const, label: 'iPhone' }, { key: 'canal' as const, label: 'Canal (para posts)' },
  ];
  protected readonly draft = signal('');
  protected readonly saving = signal(false);

  constructor() {
    effect(() => this.draft.set(this.message()));
  }

  protected save(): void {
    this.saving.set(true);
    this.api.saveBirthdayMessage(this.draft().trim() || null).subscribe({
      next: () => { this.saving.set(false); this.toast.success('Mensagem de aniversário salva.'); this.saved.emit(); },
      error: err => { this.saving.set(false); this.toast.error(problemMessage(err)); },
    });
  }
}
