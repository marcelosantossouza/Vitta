import { ChangeDetectionStrategy, Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  formatBrl, PlanCatalog, PlanTier, PlatformApi, problemMessage, PROPOSAL_STATUS_LABELS, ProposalAcceptedDto, ProposalApi, ProposalDto, ProposalLead,
  ProposalSuggestionDto, ProposalTerms, proposalTotals,
} from '@vitta/core';
import { Subject, debounceTime, switchMap, catchError, of } from 'rxjs';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Icon } from '../../shared/icon';
import { ToastService } from '../../shared/toast.service';
import { dateTime, whatsApp } from './vitta-shared';

const EMPTY_LEAD: ProposalLead = {
  brokerName: '', contactName: '', email: '', phone: '', activePolicies: 0, users: 1, insurers: '', wantsAi: true, wantsSocial: false,
};

/** Nova proposta / proposta existente: formulário curto, porte e preço sugeridos (ajustáveis), envio e aceite. */
@Component({
  selector: 'vt-proposal-editor',
  imports: [Icon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './proposal-editor.html',
  styleUrl: './proposal-editor.scss',
})
export class ProposalEditor {
  private readonly api = inject(ProposalApi);
  private readonly platform = inject(PlatformApi);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);
  private readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id');

  protected readonly money = formatBrl;
  protected readonly statusLabel = PROPOSAL_STATUS_LABELS;
  protected readonly dateTime = dateTime;
  protected readonly catalog = signal<PlanCatalog | null>(null);
  protected readonly proposal = signal<ProposalDto | null>(null);
  protected readonly lead = signal<ProposalLead>({ ...EMPTY_LEAD });
  protected readonly terms = signal<ProposalTerms | null>(null);
  protected readonly suggestion = signal<ProposalSuggestionDto | null>(null);
  /** A equipe mexeu nas condições: a sugestão não sobrescreve mais (botão "Usar sugestão"). */
  protected readonly termsTouched = signal(false);
  protected readonly validUntil = signal('');
  protected readonly saving = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly accepted = signal<ProposalAcceptedDto | null>(null);
  protected readonly declineOpen = signal(false);
  protected readonly declineReason = signal('');

  protected readonly isNew = !this.id;
  protected readonly closed = computed(() => ['Accepted', 'Declined'].includes(this.proposal()?.item.status ?? ''));
  /** As condições atuais diferem da sugestão (aí vale oferecer "Usar sugestão"). */
  protected readonly differs = computed(() => {
    const s = this.suggestion()?.terms;
    const t = this.terms();
    if (!s || !t) return false;
    const keys: (keyof ProposalTerms)[] = ['tier', 'cycle', 'monthlyPrice', 'extraUsers', 'extraUserPrice', 'setupFee', 'founder', 'trialDays'];
    return keys.some(k => s[k] !== t[k]);
  });
  protected readonly totals = computed(() => (this.terms() ? proposalTotals(this.terms()!) : null));
  /** Link completo (sem endereço público configurado o servidor devolve só o caminho). */
  protected readonly fullLink = computed(() => {
    const link = this.proposal()?.link ?? '';
    return link.startsWith('/') ? `${location.origin}${link}` : link;
  });
  protected readonly whatsAppUrl = computed(() => {
    const p = this.proposal();
    return p ? whatsApp(p.lead.phone, p.link.startsWith('/') ? p.whatsAppText.replace(p.link, this.fullLink()) : p.whatsAppText) : null;
  });

  private readonly suggest$ = new Subject<ProposalLead>();

  constructor() {
    this.platform.plans().subscribe({ next: d => this.catalog.set(d.catalog), error: () => undefined });
    this.suggest$.pipe(
      debounceTime(350),
      switchMap(l => this.api.suggest({ ...l, users: Math.max(1, l.users || 1) }).pipe(catchError(() => of(null)))),
      takeUntilDestroyed(inject(DestroyRef)),
    ).subscribe(s => {
      if (!s) return;
      this.suggestion.set(s);
      if (!this.termsTouched() && !this.closed()) this.terms.set({ ...s.terms, notes: this.terms()?.notes ?? null });
    });

    if (this.id) this.load();
    else this.suggest$.next(this.lead());
  }

  private load(): void {
    this.api.get(this.id!).subscribe({
      next: p => {
        this.proposal.set(p);
        this.lead.set({ ...p.lead, phone: p.lead.phone ?? '', insurers: p.lead.insurers ?? '' });
        this.terms.set({ ...p.terms });
        this.termsTouched.set(true);
        this.validUntil.set(p.item.validUntil);
        this.suggest$.next(this.lead());
      },
      error: err => { this.toast.error(err, 'Proposta não encontrada.'); void this.router.navigate(['/vitta/propostas']); },
    });
  }

  protected setLead(change: Partial<ProposalLead>): void {
    this.lead.update(l => ({ ...l, ...change }));
    this.suggest$.next(this.lead());
  }

  protected setTerms(change: Partial<ProposalTerms>): void {
    this.termsTouched.set(true);
    this.terms.update(t => (t ? { ...t, ...change } : t));
  }

  /** Trocar o plano traz os preços dele (fundador só no plano das regras). */
  protected choosePlan(tier: PlanTier): void {
    const c = this.catalog();
    const t = this.terms();
    if (!c || !t) return;
    const plan = c.plans.find(p => p.tier === tier)!;
    const founder = t.founder && tier === c.founderTier;
    this.setTerms({
      tier, monthlyPrice: founder ? c.founderPrice : plan.monthlyPrice, extraUserPrice: plan.extraUserPrice, setupFee: plan.setupFee, founder,
      founderMonths: founder ? c.founderMonths : 0, extraUsers: Math.max(0, (this.lead().users || 1) - plan.includedUsers),
    });
  }

  protected toggleFounder(on: boolean): void {
    const c = this.catalog();
    const t = this.terms();
    if (!c || !t) return;
    const plan = c.plans.find(p => p.tier === t.tier)!;
    this.setTerms({ founder: on, monthlyPrice: on ? c.founderPrice : plan.monthlyPrice, founderMonths: on ? c.founderMonths : 0 });
  }

  protected useSuggestion(): void {
    const s = this.suggestion();
    if (!s) return;
    this.terms.set({ ...s.terms, notes: this.terms()?.notes ?? null });
    this.termsTouched.set(false);
  }

  protected planName(tier: PlanTier): string {
    return this.catalog()?.plans.find(p => p.tier === tier)?.name ?? tier;
  }

  protected save(after?: () => void): void {
    const l = this.lead();
    const t = this.terms();
    if (!t) return;
    if (!l.brokerName.trim() || !l.contactName.trim() || !l.email.includes('@')) {
      this.error.set('Preencha corretora, contato e e-mail.');
      return;
    }
    this.saving.set(true);
    this.error.set(null);
    const lead: ProposalLead = { ...l, phone: l.phone?.trim() || null, insurers: l.insurers?.trim() || null, users: Math.max(1, l.users || 1) };
    const valid = this.validUntil() || null;
    const done = (id: string) => {
      this.saving.set(false);
      if (after) { after(); return; }
      this.toast.success('Proposta salva.');
      if (this.isNew) void this.router.navigate(['/vitta/propostas', id]);
      else this.load();
    };
    const fail = (err: unknown) => { this.saving.set(false); this.error.set(problemMessage(err, 'Não foi possível salvar a proposta.')); };
    if (this.id) this.api.update(this.id, lead, t, valid).subscribe({ next: () => done(this.id!), error: fail });
    else this.api.create(lead, t, valid).subscribe({ next: r => done(r.id), error: fail });
  }

  protected sendEmail(): void {
    this.busy.set(true);
    this.api.send(this.id!, true).subscribe({
      next: () => { this.busy.set(false); this.toast.success(`Proposta enviada para ${this.lead().email}.`); this.load(); },
      error: err => { this.busy.set(false); this.toast.error(err, 'Não foi possível enviar.'); },
    });
  }

  /** Abre o WhatsApp com o texto pronto e marca a proposta como enviada. */
  protected sendWhatsApp(): void {
    const url = this.whatsAppUrl();
    if (!url) { this.toast.error('Informe um celular com DDD para enviar pelo WhatsApp.'); return; }
    window.open(url, '_blank', 'noopener');
    this.api.send(this.id!, false).subscribe({ next: () => this.load(), error: () => undefined });
  }

  protected async copyLink(): Promise<void> {
    const p = this.proposal();
    if (!p) return;
    await navigator.clipboard.writeText(this.fullLink());
    this.toast.success('Link copiado.');
  }

  protected openPage(): void {
    const p = this.proposal();
    if (!p) return;
    const token = p.link.slice(p.link.lastIndexOf('/') + 1);
    window.open(`/proposta/${token}?previa=1`, '_blank', 'noopener');
  }

  protected downloadPdf(): void {
    this.api.pdf(this.id!).subscribe({
      next: blob => {
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = `proposta-vitta-${this.proposal()?.item.number ?? ''}.pdf`;
        a.click();
        setTimeout(() => URL.revokeObjectURL(url), 2000);
      },
      error: err => this.toast.error(err, 'Não foi possível gerar o PDF.'),
    });
  }

  protected accept(): void {
    if (!confirm(`Criar a corretora ${this.lead().brokerName} com teste grátis?`)) return;
    this.busy.set(true);
    this.api.accept(this.id!).subscribe({
      next: r => { this.busy.set(false); this.accepted.set(r); this.load(); },
      error: err => { this.busy.set(false); this.toast.error(err, 'Não foi possível aceitar.'); },
    });
  }

  protected decline(): void {
    this.busy.set(true);
    this.api.decline(this.id!, this.declineReason().trim() || null).subscribe({
      next: () => { this.busy.set(false); this.declineOpen.set(false); this.toast.success('Proposta marcada como recusada.'); this.load(); },
      error: err => { this.busy.set(false); this.toast.error(err, 'Não foi possível recusar.'); },
    });
  }

  protected date(iso: string | null): string {
    return iso ? new Date(iso.length === 10 ? iso + 'T12:00:00' : iso).toLocaleDateString('pt-BR') : '';
  }
}
