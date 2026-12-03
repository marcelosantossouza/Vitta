import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { formatDate, MIN_PASSWORD_LENGTH, PlatformApi, problemMessage, TenantListItemDto } from '@vitta/core';
import { EmptyState } from '../../shared/empty-state';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast.service';

type Dialog = { mode: 'create' } | { mode: 'rename'; tenant: TenantListItemDto };

interface Issued {
  tenant: string;
  address: string;
  name: string;
  email: string;
  password: string;
}

/** Senha provisoria legivel (sem 0/O, 1/l/I), gerada no navegador com crypto seguro. */
function generatePassword(length = 12): string {
  const chars = 'abcdefghjkmnpqrstuvwxyzABCDEFGHJKMNPQRSTUVWXYZ23456789';
  const bytes = crypto.getRandomValues(new Uint32Array(length));
  return Array.from(bytes, b => chars[b % chars.length]).join('');
}

/** "Corretora São João Ltda" -> "corretora-sao-joao-ltda" (mesma regra da API: a-z, 0-9 e hifen). */
export function slugify(name: string): string {
  return name
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, 40)
    .replace(/-+$/g, '');
}

/** Equipe da Vitta: corretoras que usam o sistema e o primeiro administrador de cada uma. */
@Component({
  selector: 'vt-platform-page',
  imports: [Icon, EmptyState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './platform-page.html',
  styleUrl: './platform-page.scss',
})
export class PlatformPage {
  private readonly api = inject(PlatformApi);
  private readonly toast = inject(ToastService);

  protected readonly min = MIN_PASSWORD_LENGTH;
  /** Cada corretora ganha slug.<dominio da Vitta> (o mesmo em que a equipe entra). */
  protected readonly baseHost = window.location.hostname;

  protected readonly tenants = signal<TenantListItemDto[]>([]);
  protected readonly loading = signal(true);
  protected readonly dialog = signal<Dialog | null>(null);
  protected readonly busy = signal(false);
  protected readonly dialogError = signal<string | null>(null);
  protected readonly issued = signal<Issued | null>(null);

  // Campos do dialogo
  protected readonly name = signal('');
  protected readonly slug = signal('');
  /** O endereco acompanha o nome ate a pessoa mexer nele. */
  private readonly slugTouched = signal(false);
  protected readonly adminName = signal('');
  protected readonly adminEmail = signal('');
  protected readonly password = signal('');

  protected readonly activeCount = computed(() => this.tenants().filter(t => t.isActive).length);

  constructor() {
    this.load();
  }

  protected load(): void {
    this.api.list().subscribe({
      next: list => {
        this.tenants.set(list);
        this.loading.set(false);
      },
      error: err => {
        this.loading.set(false);
        this.toast.error(err, 'Não foi possível carregar as corretoras.');
      },
    });
  }

  protected address(slug: string): string {
    return `${slug}.${this.baseHost}`;
  }

  protected created(t: TenantListItemDto): string {
    return formatDate(t.createdAt);
  }

  protected openCreate(): void {
    this.name.set('');
    this.slug.set('');
    this.slugTouched.set(false);
    this.adminName.set('');
    this.adminEmail.set('');
    this.password.set(generatePassword());
    this.open({ mode: 'create' });
  }

  protected openRename(tenant: TenantListItemDto): void {
    this.name.set(tenant.name);
    this.open({ mode: 'rename', tenant });
  }

  private open(d: Dialog): void {
    this.dialogError.set(null);
    this.issued.set(null);
    this.dialog.set(d);
  }

  protected close(): void {
    this.dialog.set(null);
    this.busy.set(false);
  }

  protected setName(value: string): void {
    this.name.set(value);
    if (!this.slugTouched()) this.slug.set(slugify(value));
  }

  protected setSlug(value: string): void {
    this.slugTouched.set(true);
    this.slug.set(slugify(value));
  }

  protected regenerate(): void {
    this.password.set(generatePassword());
  }

  protected async copy(text: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(text);
      this.toast.success('Copiado.');
    } catch {
      this.toast.error('Não foi possível copiar; selecione e copie manualmente.');
    }
  }

  protected save(): void {
    const d = this.dialog();
    if (!d) return;
    if (!this.name().trim()) {
      this.dialogError.set('Informe o nome da corretora.');
      return;
    }
    const fail = (err: unknown) => {
      this.busy.set(false);
      this.dialogError.set(problemMessage(err, 'Não foi possível salvar.'));
    };
    this.busy.set(true);
    this.dialogError.set(null);

    if (d.mode === 'rename') {
      this.api.rename(d.tenant.id, this.name().trim()).subscribe({
        next: () => {
          this.toast.success('Nome atualizado.');
          this.load();
          this.close();
        },
        error: fail,
      });
      return;
    }

    if (this.slug().length < 3) {
      this.busy.set(false);
      this.dialogError.set('O endereço precisa ter ao menos 3 caracteres.');
      return;
    }
    if (!this.adminName().trim() || !this.adminEmail().trim()) {
      this.busy.set(false);
      this.dialogError.set('Informe o nome e o e-mail do administrador da corretora.');
      return;
    }
    if (this.password().length < MIN_PASSWORD_LENGTH) {
      this.busy.set(false);
      this.dialogError.set(`A senha provisória precisa ter ao menos ${MIN_PASSWORD_LENGTH} caracteres.`);
      return;
    }

    const request = {
      name: this.name().trim(),
      slug: this.slug(),
      adminName: this.adminName().trim(),
      adminEmail: this.adminEmail().trim(),
      adminPassword: this.password(),
    };
    this.api.create(request).subscribe({
      next: () => {
        this.busy.set(false);
        this.toast.success('Corretora criada.');
        this.load();
        this.issued.set({
          tenant: request.name,
          address: this.address(request.slug),
          name: request.adminName,
          email: request.adminEmail.toLowerCase(),
          password: request.adminPassword,
        });
      },
      error: fail,
    });
  }

  protected toggleActive(t: TenantListItemDto): void {
    const message = t.isActive
      ? `Suspender ${t.name}? Ninguém da corretora consegue entrar e as páginas públicas dela saem do ar (nenhum dado é apagado).`
      : `Reativar ${t.name}?`;
    if (!confirm(message)) return;
    this.api.setActive(t.id, !t.isActive).subscribe({
      next: () => {
        this.toast.success(t.isActive ? 'Corretora suspensa.' : 'Corretora reativada.');
        this.load();
      },
      error: err => this.toast.error(err, 'Não foi possível alterar a corretora.'),
    });
  }

  /** Mensagem pronta para mandar ao administrador da corretora. */
  protected instructions(i: Issued): string {
    return `Olá, ${i.name.split(' ')[0]}! A ${i.tenant} já está na Vitta: https://${i.address} — login: ${i.email} — senha provisória: ${i.password} (você vai trocá-la no primeiro acesso).`;
  }
}
