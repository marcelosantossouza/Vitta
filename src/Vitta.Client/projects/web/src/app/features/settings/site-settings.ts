import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule } from '@angular/forms';
import { AuthService, DEFAULT_BRAND_SUGGESTIONS, DEFAULT_HOME_SUBTITLE, problemMessage, PublicApi, SettingsApi, SiteDto, SiteImageKind } from '@vitta/core';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast.service';
import { resizeImage as resize } from '../../shared/image-resize';
import { BrandPicker } from '../../shared/brand-picker';
import { BrandStore } from '../../shared/brand-store';

/** Seção "Site da corretora": a home page pública (logo, capa, sobre, contato, redes, SUSEP). */
@Component({
  selector: 'vt-site-settings',
  imports: [ReactiveFormsModule, Icon, BrandPicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card block">
      <div class="card__header">
        <h2><vt-icon name="building" [size]="18" /> Site da corretora</h2>
        @if (site(); as s) { @if (s.enabled) { <span class="badge badge--success">No ar</span> } @else { <span class="badge">Desligado</span> } }
      </div>
      <p class="muted small intro">
        Uma home page simples para a corretora, com o formulário de contato da página de captação. O nome e o WhatsApp
        são os mesmos da aba <strong>Captação</strong>.
      </p>

      @if (!site()) {
        @for (i of [1, 2, 3]; track i) { <div class="skeleton" style="height: 2.6rem"></div> }
      } @else {
        <form [formGroup]="form" (ngSubmit)="save()" novalidate class="block">
          <label class="switch"><input type="checkbox" formControlName="enabled" /><span>Deixar o site no ar</span></label>

          <div class="images">
            @for (k of kinds; track k.kind) {
              <div class="image">
                <span class="image__label">{{ k.label }}</span>
                <div class="image__preview" [class.image__preview--cover]="k.kind === 'cover'">
                  @if (imageUrl(k.kind); as src) { <img [src]="src" alt="" /> } @else { <span class="muted small">Sem imagem</span> }
                </div>
                <div class="image__actions">
                  <label class="btn btn--sm">
                    <vt-icon name="upload" [size]="14" /> {{ imageUrl(k.kind) ? 'Trocar' : 'Enviar' }}
                    <input type="file" accept="image/png,image/jpeg,image/webp" hidden (change)="upload(k.kind, $event)" />
                  </label>
                  @if (imageUrl(k.kind)) { <button class="btn btn--ghost btn--sm" type="button" (click)="removeImage(k.kind)">Remover</button> }
                </div>
                <span class="hint">{{ k.hint }}</span>
              </div>
            }
          </div>

          <div class="field brand">
            Cor da marca (site e topo do menu)
            <vt-brand-picker [value]="form.controls.accentColor.value" [suggestions]="brand.brand()?.suggestions ?? suggestionsFallback"
              [name]="tenantName()" [logoUrl]="brand.logoUrl()" (colorChange)="form.controls.accentColor.setValue($event)" />
          </div>

          <div class="form-grid">
            <label class="field span-all">Título da home
              <input formControlName="homeTitle" maxlength="150" [placeholder]="titlePlaceholder()" />
              <span class="hint">A frase grande no topo. Vazio usa o título da página de captação.</span>
            </label>
            <label class="field span-all">Subtítulo da home
              <textarea formControlName="homeSubtitle" rows="2" maxlength="300" [placeholder]="defaultSubtitle"></textarea>
              <span class="hint">Vazio usa o texto que aparece acima em cinza.</span>
            </label>
            <label class="field span-all">Sobre a corretora
              <textarea formControlName="about" rows="4" maxlength="2000" placeholder="Quem é você, há quanto tempo atua, como é o atendimento…"></textarea>
            </label>
            <label class="field span-all">Produtos (um por linha)
              <textarea formControlName="products" rows="4" placeholder="Seguro de vida&#10;Vida em grupo para empresas&#10;Previdência"></textarea>
            </label>
            <label class="field">Telefone<input formControlName="phone" type="tel" placeholder="(21) 3333-4444" /></label>
            <label class="field">E-mail<input formControlName="email" type="email" /></label>
            <label class="field span-all">Endereço<input formControlName="address" placeholder="Rua, número, bairro, cidade/UF" /></label>
            <label class="field">Horário de atendimento<input formControlName="hours" placeholder="Seg a sex, 9h às 18h" /></label>
            <label class="field">Instagram<input formControlName="instagram" placeholder="@corretora" /></label>
            <label class="field">Facebook<input formControlName="facebook" placeholder="corretora ou link" /></label>
            <label class="field">LinkedIn<input formControlName="linkedIn" placeholder="seu-perfil ou link" /></label>
            <label class="field">Registro SUSEP<input formControlName="susep" placeholder="Ex.: 202012345" /></label>
            <label class="field">CNPJ (opcional)<input formControlName="cnpj" /></label>
            @if (site()?.defaultHost; as defaultHost) {
              <div class="field span-all">Endereço da corretora
                <span><a [href]="'https://' + defaultHost" target="_blank" rel="noopener"><code>{{ defaultHost }}</code></a></span>
                <span class="hint">Toda corretora já tem este endereço, sem configurar nada. O HTTPS é criado sozinho no primeiro acesso.</span>
              </div>
            }
            <label class="field span-all">Domínio próprio (opcional)
              <input formControlName="host" placeholder="ex.: www.suacorretora.com.br" />
              <span class="hint">Para usar um domínio seu (ex.: www.suacorretora.com.br): aponte o DNS dele para o IP do servidor e
                informe aqui. O HTTPS é criado sozinho no primeiro acesso. Sem nenhum dos dois, a home fica em <code>/corretora</code>.</span>
            </label>
          </div>
          <p class="muted small">A SUSEP pede o número de registro do corretor na publicidade. Ele aparece no rodapé do site.</p>

          @if (error(); as message) {
            <div class="alert alert--danger"><vt-icon name="alert" [size]="18" /><span>{{ message }}</span></div>
          }
          <div class="form-actions">
            <a class="btn" href="/corretora?previa=1" target="_blank" rel="noopener">Ver prévia</a>
            <button class="btn btn--primary" type="submit" [disabled]="saving()"><vt-icon name="check" [size]="16" /> {{ saving() ? 'Salvando…' : 'Salvar' }}</button>
          </div>
        </form>
      }
    </section>
  `,
  styles: `
    .block { display: flex; flex-direction: column; gap: 1rem; max-width: 720px; }
    form.block { max-width: none; }
    .block h2 { display: flex; align-items: center; gap: 0.5rem; margin: 0; }
    .intro { margin: -0.25rem 0 0; }
    .switch { display: flex; align-items: center; gap: 0.6rem; font-weight: 550; cursor: pointer;
      input { width: 18px; height: 18px; accent-color: var(--vt-primary); } }
    .images { display: grid; gap: 1rem; grid-template-columns: minmax(0, 1fr) minmax(0, 2fr); }
    .image { display: flex; flex-direction: column; gap: 0.4rem; }
    .image__label { font-weight: 600; font-size: max(0.875rem, var(--vt-fmin)); }
    .image__preview { height: 110px; border: 1.5px dashed var(--vt-border); border-radius: var(--vt-radius-sm); display: grid; place-items: center;
      overflow: hidden; background: var(--vt-surface-2);
      img { max-width: 100%; max-height: 100%; object-fit: contain; } }
    .image__preview--cover img { width: 100%; height: 100%; object-fit: cover; }
    .image__actions { display: flex; gap: 0.4rem; label { cursor: pointer; } }
    .color { display: flex; align-items: center; gap: 0.5rem; input { width: 48px; height: 36px; padding: 2px; } }
    code { font-size: max(0.85em, var(--vt-fmin)); }
    .form-actions { display: flex; gap: 0.6rem; justify-content: flex-end; }
    @media (max-width: 600px) { .images { grid-template-columns: minmax(0, 1fr); } }
  `,
})
export class SiteSettings {
  private readonly api = inject(SettingsApi);
  private readonly publicApi = inject(PublicApi);
  private readonly toast = inject(ToastService);
  protected readonly brand = inject(BrandStore);
  protected readonly suggestionsFallback = DEFAULT_BRAND_SUGGESTIONS;
  private readonly auth = inject(AuthService);
  protected readonly tenantName = computed(() => this.auth.currentUser()?.tenantName ?? null);

  protected readonly kinds: { kind: SiteImageKind; label: string; hint: string }[] = [
    { kind: 'logo', label: 'Logo', hint: 'PNG com fundo transparente fica melhor.' },
    { kind: 'cover', label: 'Imagem de capa', hint: 'Foto horizontal (ex.: família, você atendendo). O texto fica por cima.' },
  ];

  protected readonly site = signal<SiteDto | null>(null);
  protected readonly defaultSubtitle = DEFAULT_HOME_SUBTITLE;
  /** Sem título próprio, `headline` é o da página de captação. */
  protected readonly titlePlaceholder = computed(() => (this.site()?.homeTitle ? '' : this.site()?.headline ?? ''));
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly form = inject(NonNullableFormBuilder).group({
    enabled: [false],
    host: [''],
    homeTitle: [''],
    homeSubtitle: [''],
    about: [''],
    products: [''],
    address: [''],
    phone: [''],
    email: [''],
    hours: [''],
    instagram: [''],
    facebook: [''],
    linkedIn: [''],
    susep: [''],
    cnpj: [''],
    accentColor: ['#1d4ed8'],
  });

  constructor() {
    this.load();
  }

  private load(): void {
    this.api.getSite().subscribe({
      next: s => {
        this.site.set(s);
        this.form.reset({
          enabled: s.enabled, host: s.host ?? '', homeTitle: s.homeTitle ?? '', homeSubtitle: s.homeSubtitle ?? '',
          about: s.about ?? '', products: s.products.join('\n'), address: s.address ?? '',
          phone: s.phone ?? '', email: s.email ?? '', hours: s.hours ?? '', instagram: s.instagram ?? '', facebook: s.facebook ?? '',
          linkedIn: s.linkedIn ?? '', susep: s.susep ?? '', cnpj: s.cnpj ?? '', accentColor: s.accentColor,
        });
      },
      error: err => this.error.set(problemMessage(err, 'Não foi possível carregar o site.')),
    });
  }

  protected imageUrl(kind: SiteImageKind): string | null {
    const s = this.site();
    return s ? this.publicApi.siteImageUrl(kind, kind === 'logo' ? s.logoVersion : s.coverVersion) : null;
  }

  protected save(): void {
    const v = this.form.getRawValue();
    const text = (x: string) => x.trim() || null;
    this.saving.set(true);
    this.error.set(null);
    this.api.saveSite({
      enabled: v.enabled, host: text(v.host), homeTitle: text(v.homeTitle), homeSubtitle: text(v.homeSubtitle),
      about: text(v.about), address: text(v.address), phone: text(v.phone), email: text(v.email),
      hours: text(v.hours), instagram: text(v.instagram), facebook: text(v.facebook), linkedIn: text(v.linkedIn), susep: text(v.susep),
      cnpj: text(v.cnpj), products: v.products.split('\n').map(p => p.trim()).filter(Boolean), accentColor: v.accentColor,
    }).subscribe({
      next: () => {
        this.saving.set(false);
        this.toast.success(v.enabled ? 'Site salvo e no ar.' : 'Site salvo (desligado).');
        this.load();
        this.brand.load(); // a cor do topo do menu acompanha
      },
      error: err => {
        this.saving.set(false);
        this.error.set(problemMessage(err, 'Não foi possível salvar.'));
      },
    });
  }

  protected async upload(kind: SiteImageKind, event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    try {
      const blob = await resize(file, kind === 'logo' ? 400 : 1600);
      this.api.uploadSiteImage(kind, blob).subscribe({
        next: () => {
          this.toast.success('Imagem atualizada.');
          this.load();
          this.brand.load();
        },
        error: err => this.toast.error(err, 'Não foi possível enviar a imagem.'),
      });
    } catch {
      this.toast.error(null, 'Não foi possível ler a imagem.');
    }
  }

  protected removeImage(kind: SiteImageKind): void {
    this.api.deleteSiteImage(kind).subscribe({
      next: () => { this.load(); this.brand.load(); },
      error: err => this.toast.error(err, 'Não foi possível remover.'),
    });
  }
}
