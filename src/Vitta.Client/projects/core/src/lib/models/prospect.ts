export type ProspectStage = 'New' | 'Contacted' | 'MeetingScheduled' | 'ProposalSent' | 'Won' | 'Lost';

export const PROSPECT_STAGES: readonly ProspectStage[] = [
  'New',
  'Contacted',
  'MeetingScheduled',
  'ProposalSent',
  'Won',
  'Lost',
];

/** Perfil vindo das listas: endereço e renda. Valores em reais; UF com 2 letras. */
export interface ProspectProfile {
  phone2: string | null;
  address: string | null;
  city: string | null;
  state: string | null;
  zipCode: string | null;
  birthDate: string | null;
  occupation: string | null;
  estimatedSalary: number | null;
  discounts: number | null;
  loans: number | null;
  /** Empresa (lead B2B, ex.: vida em grupo). */
  cnpj?: string | null;
  legalName?: string | null;
  activity?: string | null;
  companySize?: string | null;
  openedOn?: string | null;
  /** CPF da pessoa (só dígitos). */
  cpf?: string | null;
}

export interface ProspectInput {
  name: string;
  phone?: string | null;
  email?: string | null;
  source?: string | null;
  notes?: string | null;
  nextFollowUpOn?: string | null;
  profile?: ProspectProfile | null;
}

export interface ProspectDto {
  id: string;
  name: string;
  phone: string | null;
  email: string | null;
  source: string | null;
  stage: ProspectStage;
  nextFollowUpOn: string | null;
  notes: string | null;
  convertedClientId: string | null;
  createdAt: string;
  phone2: string | null;
  address: string | null;
  city: string | null;
  state: string | null;
  zipCode: string | null;
  birthDate: string | null;
  occupation: string | null;
  estimatedSalary: number | null;
  discounts: number | null;
  loans: number | null;
  /** Importação que criou o prospect (nulo = cadastro manual). */
  importId: string | null;
  /** Preenchido = o lead é uma empresa. */
  cnpj: string | null;
  legalName: string | null;
  /** Atividade principal (CNAE). */
  activity: string | null;
  /** ME, EPP ou Demais. */
  companySize: string | null;
  openedOn: string | null;
  /** CPF (só dígitos). */
  cpf: string | null;
  /** Quando a pessoa pediu contato pela página de captação (consentimento). */
  consentAt: string | null;
  /** Falso = pediu para não receber mensagens. */
  acceptsMessages: boolean;
}

export type LeadKind = 'Any' | 'Person' | 'Company';

/** "12345678000190" -> "12.345.678/0001-90" */
export function formatCnpj(cnpj: string | null | undefined): string {
  const d = (cnpj ?? '').replace(/\D/g, '');
  return d.length === 14 ? `${d.slice(0, 2)}.${d.slice(2, 5)}.${d.slice(5, 8)}/${d.slice(8, 12)}-${d.slice(12)}` : cnpj ?? '';
}

export type FollowUpFilter = 'Any' | 'Overdue' | 'Today' | 'Next7Days' | 'None';
export type ProspectSort = 'FollowUp' | 'SalaryDesc' | 'SalaryAsc' | 'Name' | 'Newest' | 'City';

/** Filtros da lista e do dashboard (os dois usam os mesmos). */
export interface ProspectFilter {
  search?: string;
  stage?: ProspectStage[];
  city?: string;
  state?: string;
  source?: string;
  /** Id do lote, ou 'none' = sem lote (importações antigas e cadastros manuais). */
  importId?: string;
  salaryMin?: number | null;
  salaryMax?: number | null;
  followUp?: FollowUpFilter;
  hasPhone?: boolean | null;
  kind?: LeadKind;
  companySize?: string;
  /** CPF ou CNPJ (começo, só dígitos). */
  document?: string;
}

/** Coluna do funil: os primeiros cards e o total da etapa. */
export interface BoardColumnDto {
  stage: ProspectStage;
  total: number;
  items: ProspectDto[];
}

export interface LabelCount {
  label: string;
  count: number;
}

export interface ProspectInsightsDto {
  total: number;
  open: number;
  newLast7Days: number;
  overdue: number;
  dueToday: number;
  won: number;
  lost: number;
  conversionRate: number | null;
  averageSalary: number | null;
  withSalary: number;
  byStage: LabelCount[];
  topCities: LabelCount[];
  bySource: LabelCount[];
  salaryBands: LabelCount[];
}

export interface ProspectImportItemDto {
  id: string;
  fileName: string;
  templateName: string;
  createdAt: string;
  totalRows: number;
  created: number;
  updated: number;
  skipped: number;
  /** Prospects ainda ligados ao lote. */
  stillLinked: number;
  /** Desses, quantos ainda estão em "Novo" (saem se a importação for excluída). */
  stillNew: number;
}

export interface ProspectFilterOptionsDto {
  cities: string[];
  states: string[];
  sources: string[];
  imports: ProspectImportItemDto[];
}

export interface DeleteProspectImportResultDto {
  removed: number;
  kept: number;
}

export const FOLLOW_UP_FILTER_LABELS: Record<FollowUpFilter, string> = {
  Any: 'Qualquer data',
  Overdue: 'Atrasados',
  Today: 'Para hoje',
  Next7Days: 'Próximos 7 dias',
  None: 'Sem data agendada',
};

export const PROSPECT_SORT_LABELS: Record<ProspectSort, string> = {
  FollowUp: 'Próximo contato',
  SalaryDesc: 'Maior salário',
  SalaryAsc: 'Menor salário',
  Name: 'Nome (A-Z)',
  City: 'Cidade',
  Newest: 'Mais recentes',
};

export interface ChangeStageRequest {
  stage: ProspectStage;
  nextFollowUpOn?: string | null;
}

export interface ConvertProspectRequest {
  cpf: string;
  birthDate?: string | null;
}
