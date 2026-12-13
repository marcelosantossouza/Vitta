import { ChangeDetectionStrategy, Component, computed, inject, output, signal } from '@angular/core';
import { AuthService, BrandApi, problemMessage } from '@vitta/core';
import { BrandPicker } from '../shared/brand-picker';
import { BrandStore } from '../shared/brand-store';
import { Icon } from '../shared/icon';
import { resizeImage } from '../shared/image-resize';
import { ToastService } from '../shared/toast.service';

/** Primeiro acesso do administrador: cor e logo da corretora (site e topo do menu). */
@Component({
  selector: 'vt-brand-welcome',
  imports: [BrandPicker, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="dialog-backdrop">
      <form class="dialog wide" (submit)="$event.preventDefault(); save()" novalidate>
        <div class="dialog__header">
          <h2>Boas-vindas! Qual é a cara da {{ tenantName() }}?</h2>
        </div>
        <p class="muted small intro">Escolha a cor e o logo da sua corretora. Eles aparecem no seu site e no topo do menu; o Vitta fica só
          como marca de fundo. Dá para trocar depois em Configurações &gt; Site.</p>

        <vt-brand-picker [value]="color()" [suggestions]="store.brand()?.suggestions ?? []" [name]="tenantName()"
          [logoUrl]="logoPreview() ?? store.logoUrl()" (colorChange)="color.set($event)" />

        <div class="logo">
          <label class="btn btn--sm">
            <vt-icon name="image" [size]="15" /> {{ logoPreview() || store.logoUrl() ? 'Trocar logo' : 'Enviar logo (opcional)' }}
            <input type="file" accept="image/png,image/jpeg,image/webp" hidden (change)="pickLogo($event)" />
          </label>
          <span class="muted small">PNG com fundo transparente fica melhor.</span>
        </div>

        @if (error(); as e) { <div class="alert alert--danger"><vt-icon name="alert" [size]="18" /><span>{{ e }}</span></div> }
        <div class="form-actions">
          <button class="btn btn--ghost" type="button" (click)="later()" [disabled]="busy()">Agora não</button>
          <button class="btn btn--primary" type="submit" [disabled]="busy() || !readable()">{{ busy() ? 'Salvando…' : 'Salvar' }}</button>
        </div>
      </form>
    </div>
  `,
  host: { style: "display: contents" },
  styles: `.wide { max-width: 640px; } .intro { margin: 0 0 1rem; } .logo { display: flex; align-items: center; gap: 0.6rem; flex-wrap: wrap; margin-top: 0.9rem;
    label { cursor: pointer; } }`,
})
export class BrandWelcome {
  protected readonly store = inject(BrandStore);
  private readonly api = inject(BrandApi);
  private readonly toast = inject(ToastService);
  readonly done = output<void>();

  private readonly auth = inject(AuthService);
  protected readonly tenantName = computed(() => this.auth.currentUser()?.tenantName ?? 'sua corretora');
  protected readonly color = signal(this.store.brand()?.color ?? '#1d4ed8');
  protected readonly logoPreview = signal<string | null>(null);
  private logoBlob: Blob | null = null;
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly readable = computed(() => BrandPicker.readable(this.color()));

  protected async pickLogo(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    try {
      this.logoBlob = await resizeImage(file, 400);
      const old = this.logoPreview();
      if (old) URL.revokeObjectURL(old);
      this.logoPreview.set(URL.createObjectURL(this.logoBlob));
    } catch {
      this.error.set('Não foi possível ler a imagem.');
    }
  }

  protected save(): void {
    this.busy.set(true);
    this.error.set(null);
    this.api.save(this.color()).subscribe({
      next: () => {
        const finish = () => {
          this.toast.success('Pronto! Sua marca já está no site e no menu.');
          this.store.load();
          this.done.emit();
        };
        if (this.logoBlob) {
          this.api.uploadLogo(this.logoBlob).subscribe({ next: finish, error: err => { this.busy.set(false); this.error.set(problemMessage(err, 'A cor foi salva, mas o logo não.')); } });
        } else {
          finish();
        }
      },
      error: err => { this.busy.set(false); this.error.set(problemMessage(err, 'Não foi possível salvar.')); },
    });
  }

  protected later(): void {
    this.busy.set(true);
    this.api.keep().subscribe({ next: () => { this.store.load(); this.done.emit(); }, error: () => this.done.emit() });
  }
}
