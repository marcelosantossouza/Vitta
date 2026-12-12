import { OccurrenceCategory, OccurrenceImpact } from './portfolio';

/** Um mês da carteira (seguradoras sem importação no mês repetem a última, por até 2 meses). */
export interface MonthPointDto {
  /** yyyy-MM-01 */
  month: string;
  policies: number;
  clients: number;
  premium: number;
  /** Nulo quando nenhuma planilha do mês traz comissão nem %. */
  commission: number | null;
  /** Prêmio médio por apólice. */
  averageTicket: number;
  entered: number;
  left: number;
  leftLoss: number;
  leftDeferred: number;
  leftUnexplained: number;
  enteredCommission: number;
  lostCommission: number;
  deferredCommission: number;
  unexplainedCommission: number;
  /** Seguradoras sem importação neste mês (valem os números da anterior). */
  carriedInsurers: string[];
}

export interface ExitGroupDto {
  /** Nula = saída sem explicação. */
  category: OccurrenceCategory | null;
  impact: OccurrenceImpact | null;
  count: number;
  commission: number;
}

export interface DeferralDto {
  holderName: string;
  clientId: string | null;
  category: OccurrenceCategory;
  expectedReturnMonth: string | null;
  expectedRevenue: number | null;
  replacementPolicyNumber: string | null;
}

export interface NextMonthDto {
  month: string;
  returning: number;
  /** Receita esperada dos adiamentos que voltam no mês. */
  expected: number;
  withoutValue: number;
  /** Comissão do mês atual + o que volta. */
  projected: number | null;
  items: DeferralDto[];
}

export interface ShareDto {
  label: string;
  id: string | null;
  policies: number;
  premium: number;
  commission: number | null;
  percent: number;
}

export interface ClientRankDto {
  name: string;
  clientId: string | null;
  policies: number;
  premium: number;
  commission: number | null;
  /** Comissão (ou prêmio, quando as planilhas não trazem comissão). */
  value: number;
}

export interface PolicyRankDto {
  holderName: string;
  clientId: string | null;
  policyId: string;
  insurerName: string;
  productName: string | null;
  startDate: string;
  premium: number | null;
}

export interface AnniversaryDto {
  holderName: string;
  clientId: string | null;
  policyId: string;
  insurerName: string;
  startDate: string;
  date: string;
  years: number;
  premium: number | null;
}

/** Números da carteira calculados pela Vitta (análise com IA e Dashboard). */
export interface PortfolioMetricsDto {
  insurerId: string | null;
  months: number;
  currentMonth: string | null;
  current: MonthPointDto | null;
  previous: MonthPointDto | null;
  series: MonthPointDto[];
  exitsByCategory: ExitGroupDto[];
  nextMonth: NextMonthDto | null;
  byInsurer: ShareDto[];
  byProduct: ShareDto[];
  topClients: ClientRankDto[];
  bottomClients: ClientRankDto[];
  oldest: PolicyRankDto[];
  newest: PolicyRankDto[];
  anniversaries: AnniversaryDto[];
  /** Qual valor ordenou clientes e concentração. */
  rankedBy: 'commission' | 'premium';
  hasData: boolean;
}

export type AnalysisTrigger = 'Weekly' | 'Changes' | 'Manual';
export type AnalysisEmailStatus = 'Sent' | 'EmailNotConfigured' | 'NoRecipients' | 'Failed' | 'NotRequested';

export interface PortfolioAnalysisListItemDto {
  id: string;
  createdAt: string;
  trigger: AnalysisTrigger;
  referenceMonth: string;
  summary: string | null;
  model: string | null;
  aiError: string | null;
  emailStatus: AnalysisEmailStatus;
  requestedByName: string | null;
}

export interface PortfolioAnalysisDto extends PortfolioAnalysisListItemDto {
  highlights: string[];
  attention: string[];
  recipients: string[];
  emailError: string | null;
  metrics: PortfolioMetricsDto | null;
}

export const ANALYSIS_TRIGGER_LABELS: Record<AnalysisTrigger, string> = {
  Weekly: 'Semanal',
  Changes: 'Depois de mudanças',
  Manual: 'Gerada na tela',
};

export const ANALYSIS_EMAIL_LABELS: Record<AnalysisEmailStatus, string> = {
  Sent: 'Enviada por e-mail',
  EmailNotConfigured: 'E-mail não configurado no servidor',
  NoRecipients: 'Sem administradores com e-mail',
  Failed: 'Falha no envio',
  NotRequested: 'Só no sistema',
};
