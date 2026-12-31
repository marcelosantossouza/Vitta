/** Home page pública da corretora. Nome, título e WhatsApp vêm da página de captação. */
export interface SiteInput {
  enabled: boolean;
  /** Domínio onde a home abre na raiz (ex.: corretora.usevitta.duckdns.org). */
  host: string | null;
  /** Título da home; vazio = o título da página de captação. */
  homeTitle?: string | null;
  /** Subtítulo da home; vazio = o texto padrão. */
  homeSubtitle?: string | null;
  about: string | null;
  address: string | null;
  phone: string | null;
  email: string | null;
  hours: string | null;
  instagram: string | null;
  facebook: string | null;
  linkedIn: string | null;
  susep: string | null;
  cnpj: string | null;
  products: string[];
  accentColor: string | null;
}

export interface SiteDto extends Omit<SiteInput, 'accentColor'> {
  brokerName: string;
  headline: string;
  whatsApp: string | null;
  accentColor: string;
  /** Muda quando a imagem muda; nulo = sem imagem. */
  logoVersion: string | null;
  coverVersion: string | null;
  /** O formulário de contato só aparece com a página de captação ligada. */
  leadFormEnabled: boolean;
  consentText: string;
  /** Endereço que toda corretora ganha (slug.dominio-da-vitta); o campo host é para domínio próprio. */
  defaultHost?: string | null;
  /** Página pública: o endereço acessado é o desta corretora (a raiz mostra a home). */
  matchedByHost?: boolean;
}

/** Subtítulo da home de quem não escreveu o próprio. */
export const DEFAULT_HOME_SUBTITLE =
  'Seguro de vida com atendimento próximo: a gente entende sua família e o seu momento e indica a proteção certa, sem complicação.';

export type SiteImageKind = 'logo' | 'cover';
