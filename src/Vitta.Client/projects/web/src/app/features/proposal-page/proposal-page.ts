import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { ANALYSIS_FREQUENCY_LABELS, formatBrl, problemMessage, ProposalAcceptedDto, PublicProposalApi, PublicProposalDto } from '@vitta/core';
import { Icon } from '../../shared/icon';
import { Logo } from '../../shared/logo';

/** Proposta da Vitta para uma corretora (pública, pelo link): condições, PDF, aceitar ou recusar. */
@Component({
  selector: 'vt-proposal-page',
  imports: [Icon, Logo, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './proposal-page.html',
  styleUrl: './proposal-page.scss',
})
export class ProposalPage {
  private readonly api = inject(PublicProposalApi);
  private readonly route = inject(ActivatedRoute);
  private readonly token = this.route.snapshot.paramMap.get('token')!;
  protected readonly preview = this.route.snapshot.queryParamMap.get('previa') === '1';

  protected readonly data = signal<PublicProposalDto | null>(null);
  protected readonly notFound = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly accepted = signal<ProposalAcceptedDto | null>(null);
  protected readonly declined = signal(false);
  protected readonly declining = signal(false);
  protected readonly reason = signal('');
  protected readonly money = formatBrl;
  protected readonly freq = ANALYSIS_FREQUENCY_LABELS;
  protected readonly pdfUrl = this.api.pdfUrl(this.token);
  protected readonly open = computed(() => {
    const d = this.data();
    return !!d && !d.expired && d.status !== 'Accepted' && d.status !== 'Declined';
  });
  protected readonly firstName = computed(() => this.data()?.contactName.split(' ')[0] ?? '');

  constructor() {
    this.api.get(this.token, this.preview).subscribe({ next: d => this.data.set(d), error: () => this.notFound.set(true) });
  }

  /** Aceite dos termos, da privacidade e do acordo de dados (LGPD), registrado com a proposta. */
  protected readonly terms = signal(false);

  protected accept(): void {
    if (this.preview) return;
    if (!this.terms()) {
      this.error.set('Para aceitar, marque que leu e aceita os termos de uso, a política de privacidade e o acordo de tratamento de dados.');
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    this.api.accept(this.token, true).subscribe({
      next: r => { this.busy.set(false); this.accepted.set(r); },
      error: err => { this.busy.set(false); this.error.set(problemMessage(err, 'Não foi possível aceitar agora. Tente de novo em instantes.')); },
    });
  }

  protected decline(): void {
    if (this.preview) return;
    this.busy.set(true);
    this.api.decline(this.token, this.reason().trim() || null).subscribe({
      next: () => { this.busy.set(false); this.declined.set(true); this.declining.set(false); },
      error: err => { this.busy.set(false); this.error.set(problemMessage(err, 'Não foi possível registrar.')); },
    });
  }

  protected date(iso: string): string {
    return new Date(iso + 'T12:00:00').toLocaleDateString('pt-BR');
  }
}
