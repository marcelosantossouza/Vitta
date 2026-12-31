import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { AuthService, DEFAULT_HOME_SUBTITLE, PublicApi, SiteDto } from '@vitta/core';
import { Icon, IconName } from '../../shared/icon';
import { LeadForm } from '../lead-page/lead-form';

/** Icone do produto pelo nome (o resto fica com o escudo). */
function productIcon(name: string): IconName {
  const n = name.toLowerCase();
  if (n.includes('grupo') || n.includes('empresa') || n.includes('funcion')) return 'users';
  if (n.includes('previd') || n.includes('aposent') || n.includes('renda')) return 'money';
  if (n.includes('acidente') || n.includes('doen')) return 'alert';
  return 'shield';
}

/** Frase curta do card do produto (generica, sem prometer cobertura). */
function productBlurb(name: string): string {
  const n = name.toLowerCase();
  if (n.includes('grupo') || n.includes('empresa') || n.includes('funcion')) return 'Benefício para a equipe da sua empresa, com custo que cabe no orçamento.';
  if (n.includes('previd') || n.includes('aposent') || n.includes('renda')) return 'Planeje o futuro e a aposentadoria com a orientação de quem entende.';
  if (n.includes('acidente')) return 'Proteção para imprevistos do dia a dia, para você seguir em frente.';
  if (n.includes('doen')) return 'Apoio financeiro no diagnóstico de doenças graves, quando mais importa.';
  if (n.includes('vida')) return 'Garanta a tranquilidade de quem você ama, aconteça o que acontecer.';
  return 'Fale com a gente para entender as opções e encontrar a melhor para você.';
}

/** Aceita URL completa, "instagram.com/x" ou "@x". */
function socialUrl(value: string | null, base: string): string | null {
  const v = value?.trim();
  if (!v) return null;
  if (/^https?:\/\//i.test(v)) return v;
  if (v.includes('.')) return `https://${v}`;
  return `${base}${v.replace(/^@/, '')}`;
}

/** "21999990000" -> "(21) 99999-0000". */
function formatPhone(digits: string): string {
  const d = digits.replace(/\D/g, '').replace(/^55(?=\d{10,11}$)/, '');
  if (d.length === 11) return `(${d.slice(0, 2)}) ${d.slice(2, 7)}-${d.slice(7)}`;
  if (d.length === 10) return `(${d.slice(0, 2)}) ${d.slice(2, 6)}-${d.slice(6)}`;
  return digits;
}

/** Home page publica da corretora: capa, sobre, produtos, contato (formulario com consentimento) e rodape com SUSEP. */
@Component({
  selector: 'vt-broker-home',
  imports: [RouterLink, Icon, LeadForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './broker-home.html',
  styleUrl: './broker-home.scss',
  host: { '[style.--accent]': 'site()?.accentColor' },
})
export class BrokerHome {
  private readonly api = inject(PublicApi);
  private readonly preview = inject(ActivatedRoute).snapshot.queryParamMap.has('previa') && inject(AuthService).isAuthenticated();

  protected readonly site = signal<SiteDto | null>(null);
  protected readonly state = signal<'loading' | 'off' | 'on'>('loading');
  protected readonly year = new Date().getFullYear();
  protected readonly defaultSubtitle = DEFAULT_HOME_SUBTITLE;
  protected readonly productIcon = productIcon;
  protected readonly productBlurb = productBlurb;

  protected readonly logo = computed(() => this.api.siteImageUrl('logo', this.site()?.logoVersion ?? null));
  protected readonly cover = computed(() => this.api.siteImageUrl('cover', this.site()?.coverVersion ?? null));
  protected readonly initial = computed(() => (this.site()?.brokerName ?? '?').trim().charAt(0).toUpperCase());

  protected readonly whatsAppLink = computed(() => {
    const phone = this.site()?.whatsApp;
    if (!phone) return null;
    const number = phone.length <= 11 ? `55${phone}` : phone;
    return `https://wa.me/${number}?text=${encodeURIComponent('Olá! Vim pelo site e gostaria de falar sobre seguro de vida.')}`;
  });

  protected readonly whatsAppLabel = computed(() => formatPhone(this.site()?.whatsApp ?? ''));

  /** Itens do card da capa: os produtos da corretora (ou um texto padrao). */
  protected readonly heroProducts = computed(() => {
    const products = this.site()?.products ?? [];
    return products.length ? products.slice(0, 4) : ['Seguro de vida individual', 'Proteção da renda da família', 'Atendimento do início ao fim'];
  });

  protected readonly hasFacts = computed(() => {
    const s = this.site();
    return !!s && !!(s.susep || s.cnpj || s.address || s.hours);
  });

  protected readonly socials = computed(() => {
    const s = this.site();
    if (!s) return [];
    const list: { icon: IconName; label: string; url: string | null }[] = [
      { icon: 'instagram', label: 'Instagram', url: socialUrl(s.instagram, 'https://instagram.com/') },
      { icon: 'facebook', label: 'Facebook', url: socialUrl(s.facebook, 'https://facebook.com/') },
      { icon: 'linkedin', label: 'LinkedIn', url: socialUrl(s.linkedIn, 'https://linkedin.com/in/') },
    ];
    return list.filter((n): n is { icon: IconName; label: string; url: string } => !!n.url);
  });

  protected readonly mapsLink = computed(() => {
    const address = this.site()?.address;
    return address ? `https://www.google.com/maps/search/?api=1&query=${encodeURIComponent(address)}` : null;
  });

  protected readonly phoneLink = computed(() => {
    const digits = (this.site()?.phone ?? '').replace(/\D/g, '');
    return digits ? `tel:+55${digits}` : null;
  });

  constructor() {
    this.api.site().subscribe({
      next: s => {
        this.site.set(s);
        this.state.set(s.enabled || this.preview ? 'on' : 'off');
        if (s.brokerName) document.title = `${s.brokerName} — Seguro de vida`;
      },
      error: () => this.state.set('off'),
    });
  }

  protected scrollTo(id: string, event: Event): void {
    event.preventDefault();
    document.getElementById(id)?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }
}
