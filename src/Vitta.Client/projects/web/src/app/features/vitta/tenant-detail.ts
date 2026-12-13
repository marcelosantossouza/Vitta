import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  AiProviderInfo, AiSettingsInput, ANALYSIS_FREQUENCY_LABELS, AUDIT_ACTION_LABELS, AuthService, BillingCycle, formatBrl, MIN_PASSWORD_LENGTH,
  PlanCatalog, PlanTier, PlatformApi, problemMessage,
  TENANT_STATUS_LABELS, TenantDetailDto, TenantModule, TenantStatus, TenantUserDto, USER_ROLE_LABELS, AccountApi } from '@vitta/core';
import { BillingPanel } from '../../shared/billing-panel';
import { BrandPicker } from '../../shared/brand-picker';
import { Icon } from '../../shared/icon';
import { resizeImage } from '../../shared/image-resize';
import { ToastService } from '../../shared/toast.service';
import { AiChoicePicker } from './ai-choice-picker';
import { ago, compact, dateTime, generatePassword, num, slugify, statusBadge, whatsApp } from './vitta-shared';

/** Detalhe da corretora na area da Vitta: dados editaveis, numeros, usuarios, IA, suporte e auditoria. */
@Component({
  selector: 'vt-tenant-detail',
  imports: [Icon, RouterLink, AiChoicePicker, BrandPicker, BillingPanel],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './tenant-detail.html',
  styleUrl: './tenant-detail.scss',
})
export class TenantDetail {
  private readonly api = inject(PlatformApi);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);
  private readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id')!;

  protected readonly statusLabels = TENANT_STATUS_LABELS;
  protected readonly roleLabels = USER_ROLE_LABELS;
  protected readonly auditLabels = AUDIT_ACTION_LABELS;
  protected readonly statusBadge = statusBadge;
  protected readonly ago = ago;
  protected readonly dateTime = dateTime;
  protected readonly num = num;
  protected readonly compact = compact;
  protected readonly whatsApp = whatsApp;
  protected readonly statuses: TenantStatus[] = ['Active', 'Trial', 'Suspended'];
  protected readonly baseHost = window.location.hostname;

  protected readonly data = signal<TenantDetailDto | null>(null);
  protected readonly loading = signal(true);
  protected readonly providers = signal<AiProviderInfo[]>([]);

  // Formulario
  protected readonly name = signal('');
  protected readonly slug = signal('');
  protected readonly status = signal<TenantStatus>('Active');
  protected readonly domain = signal('');
  protected readonly primaryAdmin = signal('');
  protected readonly modules = signal<TenantModule[]>([]);
  protected readonly saving = signal(false);
  protected readonly formError = signal<string | null>(null);

  // IA
  protected readonly customAi = signal(false);
  protected readonly aiChoice = signal<AiSettingsInput | null>(null);
  protected readonly savingAi = signal(false);

  // Marca
  protected readonly brandColor = signal('#1d4ed8');
  protected readonly logoUrl = signal<string | null>(null);
  protected readonly savingBrand = signal(false);

  // Plano
  protected readonly catalog = signal<PlanCatalog | null>(null);
  protected readonly planTier = signal<PlanTier>('Medium');
  protected readonly planCycle = signal<BillingCycle>('Monthly');
  protected readonly trialEnd = signal('');
  protected readonly founderOn = signal(false);
  protected readonly founderPrice = signal(117);
  protected readonly founderUntil = signal('');
  protected readonly applyModules = signal(true);
  protected readonly savingPlan = signal(false);
  protected readonly money = formatBrl;
  protected readonly freqLabel = ANALYSIS_FREQUENCY_LABELS;
  /** Prévia do preço com o plano escolhido (equipe atual). */
  protected readonly planPreview = computed(() => {
    const c = this.catalog();
    const d = this.data();
    if (!c || !d) return null;
    const plan = c.plans.find(p => p.tier === this.planTier())!;
    const users = d.plan?.users ?? d.tenant.userCount;
    const base = this.founderOn() ? this.founderPrice() : plan.monthlyPrice;
    const extra = Math.max(0, users - plan.includedUsers);
    const monthly = base + extra * plan.extraUserPrice;
    return { plan, users, extra, monthly, annual: monthly * c.annualMonthsCharged, setup: plan.setupFee };
  });

  // Suporte
  protected readonly supportOpen = signal(false);
  protected readonly reason = signal('');
  protected readonly entering = signal(false);
  protected readonly supportError = signal<string | null>(null);

  // Senha redefinida (mostrada uma vez)
  protected readonly issued = signal<{ user: TenantUserDto; password: string } | null>(null);

  protected readonly admins = computed(() => (this.data()?.users ?? []).filter(u => u.role === 'Admin' && u.isActive));
  protected readonly setupItems = computed(() => {
    const s = this.data()?.setup;
    if (!s) return [];
    return [
      { done: s.insurersWithImports > 0, label: s.insurersWithImports > 0 ? `Carteira importada de ${s.insurersWithImports} seguradora(s)` : 'Nenhuma carteira importada' },
      { done: s.templates > 0, label: `${s.templates} modelo(s) de planilha próprio(s)` },
      { done: s.notificationRecipients > 0, label: s.notificationRecipients > 0 ? `Resumo por e-mail para ${s.notificationRecipients} pessoa(s)` : 'Resumo por e-mail sem destinatários' },
      { done: s.siteEnabled, label: s.siteEnabled ? (s.siteHasSusep ? 'Site no ar, com SUSEP' : 'Site no ar, sem SUSEP') : 'Site desligado' },
      { done: s.leadPageEnabled, label: s.leadPageEnabled ? 'Página de captação ligada' : 'Página de captação desligada' },
      { done: s.socialAccounts > 0, label: s.socialAccounts > 0 ? `${s.socialAccounts} rede(s) social(is) conectada(s)` : 'Nenhuma rede social conectada' },
    ];
  });

  constructor() {
    this.api.plans().subscribe({ next: d => this.catalog.set(d.catalog), error: () => undefined });
    this.load();
    this.api.ai().subscribe({ next: ai => this.providers.set(ai.providers), error: () => undefined });
  }

  private load(): void {
    this.api.detail(this.id).subscribe({
      next: d => {
        this.data.set(d);
        this.name.set(d.tenant.name);
        this.slug.set(d.tenant.slug);
        this.status.set(d.tenant.status);
        this.domain.set(d.tenant.domain ?? '');
        this.primaryAdmin.set(d.users.find(u => u.isPrimary)?.id ?? '');
        this.modules.set([...d.tenant.modules]);
        this.customAi.set(!!d.ai);
        this.brandColor.set(d.brand?.color ?? '#1d4ed8');
        this.loadLogo(d.brand?.logoVersion ?? null);
        const p = d.plan;
        this.planTier.set(p?.tier ?? 'Medium');
        this.planCycle.set(p?.cycle ?? 'Monthly');
        this.trialEnd.set(p?.trialEndsAt ? p.trialEndsAt.slice(0, 10) : '');
        this.founderOn.set(p?.founderPrice != null);
        if (p?.founderPrice != null) this.founderPrice.set(p.founderPrice);
        this.founderUntil.set(p?.founderUntil ?? '');
        this.loading.set(false);
      },
      error: err => {
        this.loading.set(false);
        this.toast.error(err, 'Não foi possível carregar a corretora.');
        void this.router.navigate(['/vitta/corretoras']);
      },
    });
  }

  protected toggleModule(m: TenantModule, on: boolean): void {
    this.modules.update(list => (on ? [...new Set([...list, m])] : list.filter(x => x !== m)));
  }

  protected save(): void {
    if (!this.name().trim()) {
      this.formError.set('Informe o nome da corretora.');
      return;
    }
    this.formError.set(null);
    this.saving.set(true);
    this.api.update(this.id, {
      name: this.name().trim(),
      slug: slugify(this.slug()),
      status: this.status(),
      domain: this.domain().trim() || null,
      primaryAdminUserId: this.primaryAdmin() || null,
      modules: this.modules(),
    }).subscribe({
      next: () => {
        this.saving.set(false);
        this.toast.success('Corretora salva.');
        this.load();
      },
      error: err => {
        this.saving.set(false);
        this.formError.set(problemMessage(err, 'Não foi possível salvar.'));
      },
    });
  }

  protected saveAi(): void {
    const choice = this.customAi() ? this.aiChoice() : null;
    if (this.customAi() && !choice) {
      this.toast.error('Escolha o modelo da exceção.');
      return;
    }
    this.savingAi.set(true);
    this.api.setTenantAi(this.id, choice ?? { provider: null, model: null, effort: null }).subscribe({
      next: () => {
        this.savingAi.set(false);
        this.toast.success(choice ? 'Exceção de IA salva para esta corretora.' : 'Corretora voltou a usar a IA padrão da Vitta.');
        this.load();
      },
      error: err => {
        this.savingAi.set(false);
        this.toast.error(err, 'Não foi possível salvar a IA.');
      },
    });
  }

  protected resetPassword(u: TenantUserDto): void {
    if (!confirm(`Gerar uma senha provisória para ${u.name}? A senha atual deixa de valer.`)) return;
    const password = generatePassword();
    this.api.resetUserPassword(this.id, u.id, password).subscribe({
      next: () => this.issued.set({ user: u, password }),
      error: err => this.toast.error(err, 'Não foi possível redefinir a senha.'),
    });
  }

  protected toggleUser(u: TenantUserDto): void {
    if (u.isActive && !confirm(`Desativar ${u.name}? A pessoa não consegue mais entrar (nada é apagado).`)) return;
    this.api.setUserActive(this.id, u.id, !u.isActive).subscribe({
      next: () => {
        this.toast.success(u.isActive ? 'Usuário desativado.' : 'Usuário reativado.');
        this.load();
      },
      error: err => this.toast.error(err, 'Não foi possível alterar o usuário.'),
    });
  }

  protected async copy(text: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(text);
      this.toast.success('Copiado.');
    } catch {
      this.toast.error('Não foi possível copiar; selecione e copie manualmente.');
    }
  }

  protected passwordMessage(i: { user: TenantUserDto; password: string }): string {
    return `Olá, ${i.user.name.split(' ')[0]}! Sua senha provisória da Vitta: ${i.password} (login ${i.user.email}). Você troca no próximo acesso.`;
  }

  /** Desfaz o cancelamento feito pela corretora (#20). */
  private readonly accountApi = inject(AccountApi);
  protected readonly reactivating = signal(false);

  protected reactivate(): void {
    this.reactivating.set(true);
    this.accountApi.reactivateTenant(this.id).subscribe({
      next: () => { this.reactivating.set(false); this.toast.success('Conta reativada.'); this.load(); },
      error: err => { this.reactivating.set(false); this.toast.error(err, 'Não foi possível reativar.'); },
    });
  }

  protected openSupport(): void {
    this.reason.set('');
    this.supportError.set(null);
    this.supportOpen.set(true);
  }

  protected enterSupport(): void {
    const reason = this.reason().trim();
    if (reason.length < 5) {
      this.supportError.set('Escreva o motivo (ao menos 5 caracteres). Ele fica registrado na auditoria.');
      return;
    }
    this.entering.set(true);
    this.api.enterSupport(this.id, reason).subscribe({
      next: response => {
        this.auth.startSupport(response);
        void this.router.navigateByUrl('/painel');
      },
      error: err => {
        this.entering.set(false);
        this.supportError.set(problemMessage(err, 'Não foi possível entrar como a corretora.'));
      },
    });
  }

  protected readonly min = MIN_PASSWORD_LENGTH;

  protected useFounderDefaults(on: boolean): void {
    this.founderOn.set(on);
    const c = this.catalog();
    if (on && c) {
      this.founderPrice.set(c.founderPrice);
      this.planTier.set(c.founderTier);
      this.founderUntil.set('');
    }
  }

  protected savePlan(): void {
    this.savingPlan.set(true);
    this.api.saveTenantPlan(this.id, {
      tier: this.planTier(),
      cycle: this.planCycle(),
      // Fim do dia escolhido, no horário de Brasília.
      trialEndsAt: this.trialEnd() ? `${this.trialEnd()}T23:59:00-03:00` : null,
      founder: this.founderOn() ? this.founderPrice() : null,
      founderUntil: this.founderOn() && this.founderUntil() ? this.founderUntil() : null,
      applyModules: this.applyModules(),
    }).subscribe({
      next: () => { this.savingPlan.set(false); this.toast.success('Plano salvo.'); this.load(); },
      error: err => { this.savingPlan.set(false); this.toast.error(err, 'Não foi possível salvar o plano.'); },
    });
  }

  private loadLogo(version: string | null): void {
    const old = this.logoUrl();
    if (old) URL.revokeObjectURL(old);
    this.logoUrl.set(null);
    if (version) this.api.tenantLogo(this.id).subscribe({ next: b => this.logoUrl.set(URL.createObjectURL(b)), error: () => undefined });
  }

  protected saveBrand(): void {
    if (!BrandPicker.readable(this.brandColor())) {
      this.toast.error('Cor clara demais para o texto branco. Escolha um tom mais escuro.');
      return;
    }
    this.savingBrand.set(true);
    this.api.setBrand(this.id, this.brandColor()).subscribe({
      next: () => { this.savingBrand.set(false); this.toast.success('Cor da marca salva.'); this.load(); },
      error: err => { this.savingBrand.set(false); this.toast.error(err, 'Não foi possível salvar a cor.'); },
    });
  }

  protected async uploadLogo(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    try {
      const blob = await resizeImage(file, 400);
      this.api.uploadTenantLogo(this.id, blob).subscribe({
        next: () => { this.toast.success('Logo enviado.'); this.load(); },
        error: err => this.toast.error(err, 'Não foi possível enviar o logo.'),
      });
    } catch {
      this.toast.error('Não foi possível ler a imagem.');
    }
  }

  protected removeLogo(): void {
    if (!confirm('Remover o logo da corretora?')) return;
    this.api.deleteTenantLogo(this.id).subscribe({
      next: () => { this.toast.success('Logo removido.'); this.load(); },
      error: err => this.toast.error(err, 'Não foi possível remover.'),
    });
  }
}
