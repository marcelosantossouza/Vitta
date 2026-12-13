import { RouterLink } from '@angular/router';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { AuthService, SettingsApi, TenantAiInfoDto } from '@vitta/core';
import { Icon } from '../../shared/icon';
import { LeadPageSettings } from './lead-page-settings';
import { SiteSettings } from './site-settings';
import { NotificationSettings } from './notification-settings';
import { SocialSettings } from './social-settings';
import { ToastService } from '../../shared/toast.service';

/** Configuracoes da corretora. IA, e-mail e apps das redes sao fornecidos pela Vitta (area da Vitta). */
@Component({
  selector: 'vt-settings-page',
  imports: [RouterLink, Icon, NotificationSettings, LeadPageSettings, SiteSettings, SocialSettings],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './settings-page.html',
  styleUrl: './settings-page.scss',
})
export class SettingsPage {
  private readonly api = inject(SettingsApi);
  private readonly toast = inject(ToastService);
  protected readonly growth = inject(AuthService).hasModule('Growth');

  protected readonly loading = signal(true);
  protected readonly data = signal<TenantAiInfoDto | null>(null);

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
