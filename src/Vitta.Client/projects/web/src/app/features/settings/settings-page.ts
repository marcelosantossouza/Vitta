import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { AuthService, SettingsApi, TenantAiInfoDto } from '@vitta/core';
import { Icon } from '../../shared/icon';
import { LeadPageSettings } from './lead-page-settings';
import { SiteSettings } from './site-settings';
import { NotificationSettings } from './notification-settings';
import { ClientMailSettings } from './client-mail-settings';
import { SocialSettings } from './social-settings';
import { SETTINGS_TABS, SettingsTab, tabFromUrl } from './settings-tabs';
import { ToastService } from '../../shared/toast.service';

/** Configuracoes da corretora, em abas. IA, e-mail e apps das redes sao fornecidos pela Vitta (area da Vitta). */
@Component({
  selector: 'vt-settings-page',
  imports: [DatePipe, RouterLink, Icon, NotificationSettings, LeadPageSettings, SiteSettings, SocialSettings, ClientMailSettings],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './settings-page.html',
  styleUrl: './settings-page.scss',
})
export class SettingsPage {
  private readonly api = inject(SettingsApi);
  private readonly toast = inject(ToastService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly auth = inject(AuthService);
  protected readonly growth = this.auth.hasModule('Growth');
  protected readonly savingAi = signal(false);

  protected readonly loading = signal(true);
  protected readonly data = signal<TenantAiInfoDto | null>(null);

  protected readonly tabs = SETTINGS_TABS;
  protected readonly tab = signal<SettingsTab>(tabFromUrl(this.route.snapshot.queryParamMap, this.route.snapshot.fragment));
  /** Abas já abertas continuam montadas (escondidas): trocar de aba não perde o que foi digitado e não salvo. */
  protected readonly opened = signal<ReadonlySet<SettingsTab>>(new Set([this.tab()]));

  protected select(tab: SettingsTab): void {
    this.tab.set(tab);
    this.opened.update(s => new Set(s).add(tab));
    void this.router.navigate([], { relativeTo: this.route, queryParams: { aba: tab }, replaceUrl: true });
  }

  protected setAi(enabled: boolean, box: HTMLInputElement): void {
    if (!enabled && !confirm('Desligar a IA para toda a corretora? Análises, posts, textos e leitura de planilhas com IA param até alguém religar. Nada é apagado.')) {
      box.checked = true;
      return;
    }
    this.savingAi.set(true);
    this.api.setAiEnabled(enabled).subscribe({
      next: () => {
        this.savingAi.set(false);
        this.data.update(d => (d ? { ...d, enabled, turnedOffAt: enabled ? null : new Date().toISOString() } : d));
        this.auth.refreshUser(); // os botões de IA das outras telas acompanham
        this.toast.success(enabled ? 'IA ligada.' : 'IA desligada para toda a corretora.');
      },
      error: err => {
        this.savingAi.set(false);
        box.checked = !enabled;
        this.toast.error(err, 'Não foi possível mudar a IA.');
      },
    });
  }

  constructor() {
    this.api.getAi().subscribe({
      next: dto => {
        this.data.set(dto);
        this.loading.set(false);
      },
      error: err => {
        this.loading.set(false);
        this.toast.error(err, 'Não foi possível carregar as configurações.');
      },
    });
  }
}
