import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import {
  MIN_PASSWORD_LENGTH, PlatformApi, problemMessage, TENANT_MODULE_LABELS, PlanTier, TENANT_STATUS_LABELS, TenantListItemDto, TenantStatus,
} from '@vitta/core';
import { BrandPicker } from '../../shared/brand-picker';
import { EmptyState } from '../../shared/empty-state';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast.service';
import { ago, generatePassword, slugify, statusBadge, whatsApp } from './vitta-shared';

interface Issued {
  tenant: string;
  address: string;
  name: string;
  email: string;
  password: string;
}

type Filter = 'all' | TenantStatus | 'idle';

/** Area da Vitta: corretoras em cards (situacao, contato do administrador, ultimo acesso, modulos). */
@Component({
  selector: 'vt-tenants-page',
  imports: [Icon, EmptyState, RouterLink, BrandPicker],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './tenants-page.html',
  styleUrl: './tenants-page.scss',
})
export class TenantsPage {
  private readonly api = inject(PlatformApi);
  private readonly toast = inject(ToastService);

  protected readonly min = MIN_PASSWORD_LENGTH;
  protected readonly statusLabels = TENANT_STATUS_LABELS;
  protected readonly moduleLabels = TENANT_MODULE_LABELS;
  protected readonly statusBadge = statusBadge;
  protected readonly ago = ago;
  protected readonly whatsApp = whatsApp;
  /** Cada corretora ganha slug.<dominio da Vitta> (o mesmo em que a equipe entra). */
  protected readonly baseHost = window.location.hostname;

  protected readonly tenants = signal<TenantListItemDto[]>([]);
  protected readonly loading = signal(true);
  protected readonly filter = signal<Filter>('all');
  protected readonly search = signal('');
  protected readonly creating = signal(false);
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
  protected readonly status = signal<TenantStatus>('Trial');
  protected readonly plan = signal<PlanTier>('Medium');
  /** Cor da marca no cadastro (nula = o administrador escolhe no primeiro acesso). */
  protected readonly brandColor = signal<string | null>(null);

  protected readonly counts = computed(() => {
    const list = this.tenants();
    return {
      all: list.length,
      Active: list.filter(t => t.status === 'Active').length,
      Trial: list.filter(t => t.status === 'Trial').length,
      Suspended: list.filter(t => t.status === 'Suspended').length,
      idle: list.filter(t => this.isIdle(t)).length,
    };
  });

  protected readonly visible = computed(() => {
    const f = this.filter();
    const q = slugify(this.search());
    return this.tenants().filter(t =>
      (f === 'all' || (f === 'idle' ? this.isIdle(t) : t.status === f)) &&
      (!q || slugify(`${t.name} ${t.slug} ${t.adminName ?? ''} ${t.adminEmail ?? ''}`).includes(q)),
    );
  });

  protected readonly filters: { key: Filter; label: string }[] = [
    { key: 'all', label: 'Todas' },
    { key: 'Active', label: 'Ativas' },
    { key: 'Trial', label: 'Teste grátis' },
    { key: 'idle', label: 'Sem acesso' },
    { key: 'Suspended', label: 'Suspensas' },
  ];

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

  /** Ninguem entra ha 15 dias ou mais (ou nunca entrou), sem contar as suspensas. */
  protected isIdle(t: TenantListItemDto): boolean {
    return t.status !== 'Suspended' && (t.idleDays === null || t.idleDays >= 15);
  }

  protected address(t: { slug: string; domain?: string | null }): string {
    return t.domain || `${t.slug}.${this.baseHost}`;
  }

  protected count(key: Filter): number {
    return this.counts()[key];
  }

  protected openCreate(): void {
    this.name.set('');
    this.slug.set('');
    this.slugTouched.set(false);
    this.adminName.set('');
    this.adminEmail.set('');
    this.status.set('Trial');
    this.plan.set('Medium');
    this.brandColor.set(null);
    this.password.set(generatePassword());
    this.dialogError.set(null);
    this.issued.set(null);
    this.creating.set(true);
  }

  protected close(): void {
    this.creating.set(false);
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
    const fail = (message: string) => {
      this.busy.set(false);
      this.dialogError.set(message);
    };
    if (!this.name().trim()) return fail('Informe o nome da corretora.');
    if (this.slug().length < 3) return fail('O endereço precisa ter ao menos 3 caracteres.');
    if (!this.adminName().trim() || !this.adminEmail().trim()) return fail('Informe o nome e o e-mail do administrador da corretora.');
    if (this.password().length < MIN_PASSWORD_LENGTH) return fail(`A senha provisória precisa ter ao menos ${MIN_PASSWORD_LENGTH} caracteres.`);
    const color = this.brandColor();
    if (color && !BrandPicker.readable(color)) return fail('Cor clara demais para o texto branco. Escolha um tom mais escuro.');

    this.busy.set(true);
    this.dialogError.set(null);
    const request = {
      name: this.name().trim(),
      slug: this.slug(),
      adminName: this.adminName().trim(),
      adminEmail: this.adminEmail().trim(),
      adminPassword: this.password(),
      status: this.status(),
      plan: this.plan(),
      brandColor: this.brandColor(),
    };
    this.api.create(request).subscribe({
      next: () => {
        this.busy.set(false);
        this.toast.success('Corretora criada.');
        this.load();
        this.issued.set({
          tenant: request.name,
          address: this.address({ slug: request.slug }),
          name: request.adminName,
          email: request.adminEmail.toLowerCase(),
          password: request.adminPassword,
        });
      },
      error: err => fail(problemMessage(err, 'Não foi possível criar a corretora.')),
    });
  }

  protected toggleActive(t: TenantListItemDto): void {
    const suspend = t.status !== 'Suspended';
    const message = suspend
      ? `Suspender ${t.name}? Ninguém da corretora consegue entrar e as páginas públicas dela saem do ar (nenhum dado é apagado).`
      : `Reativar ${t.name}?`;
    if (!confirm(message)) return;
    this.api.setActive(t.id, !suspend).subscribe({
      next: () => {
        this.toast.success(suspend ? 'Corretora suspensa.' : 'Corretora reativada.');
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
