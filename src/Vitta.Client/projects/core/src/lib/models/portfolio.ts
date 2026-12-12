export type PortfolioChangeType = 'Entered' | 'Left' | 'Changed';

export interface PortfolioImportDto {
  id: string;
  insurerId: string;
  insurerName: string;
  /** yyyy-MM-01 */
  referenceMonth: string;
  fileName: string;
  status: string;
  totalRows: number;
  entered: number;
  left: number;
  changed: number;
  isFirstImport: boolean;
  createdAt: string;
  /** Saídas com ocorrência marcada ("2 saídas, as 2 explicadas"). */
  leftExplained: number;
  /** Saídas explicadas como adiamento (não são perda real). */
  leftDeferred: number;
}

export interface PortfolioChangeDto {
  id: string;
  importId: string;
  referenceMonth: string;
  insurerName: string;
  type: PortfolioChangeType;
  policyNumber: string;
  holderName: string;
  holderCpf: string | null;
  detail: string | null;
  clientId: string | null;
  /** Ocorrência que explica a saída/mudança (nula = sem explicação). */
  occurrence: OccurrenceSummaryDto | null;
}

/** O que aconteceu com o cliente que saiu ou mudou. */
export type OccurrenceCategory =
  | 'PlanMigration' | 'PolicyChange' | 'CancelledByClient' | 'NonPayment' | 'BrokerChange' | 'Death' | 'Other';

/** Perda real ou só adiamento (a receita volta depois). */
export type OccurrenceImpact = 'Loss' | 'Deferral';

export interface OccurrenceSummaryDto {
  id: string;
  category: OccurrenceCategory;
  impact: OccurrenceImpact;
  description: string | null;
  /** yyyy-MM-01 */
  expectedReturnMonth: string | null;
  expectedRevenue: number | null;
  replacementPolicyNumber: string | null;
  markedByName: string | null;
  createdAt: string;
}

/** Ocorrência no histórico do cliente. */
export interface PortfolioOccurrenceDto extends OccurrenceSummaryDto {
  clientId: string | null;
  holderName: string;
  holderCpf: string | null;
  insurerId: string | null;
  insurerName: string | null;
  policyNumber: string | null;
  policyId: string | null;
  portfolioChangeId: string | null;
  /** yyyy-MM-01: mês da saída/mudança. */
  referenceMonth: string;
  replacementPolicyId: string | null;
  updatedByName: string | null;
  updatedAt: string | null;
}

/** Campos editáveis da ocorrência. */
export interface OccurrenceInput {
  category: OccurrenceCategory;
  /** Só vale para "Outro"; nas demais o impacto é o da categoria. */
  impact?: OccurrenceImpact | null;
  description?: string | null;
  /** yyyy-MM-01 */
  referenceMonth?: string | null;
  expectedReturnMonth?: string | null;
  expectedRevenue?: number | null;
  replacementPolicyId?: string | null;
  replacementPolicyNumber?: string | null;
}

/** Marcar ocorrência: na saída da importação (depois) ou no cliente (antes de importar). */
export interface CreateOccurrenceRequest {
  portfolioChangeId?: string | null;
  clientId?: string | null;
  policyId?: string | null;
  occurrence: OccurrenceInput;
}

export interface PortfolioImportDetailDto extends PortfolioImportDto {
  changes: PortfolioChangeDto[];
  totals: ImportTotalsDto;
  /** Só na resposta da importação: o que entrou em Clientes e Apólices. */
  bookSync?: BookSyncResultDto | null;
}

/** O que a importação fez no cadastro de clientes e apólices. */
export interface BookSyncResultDto {
  clientsCreated: number;
  policiesCreated: number;
  policiesUpdated: number;
  /** Linhas sem nº da apólice que não bateram com nenhuma apólice cadastrada. */
  skippedWithoutNumber: number;
  /** Linhas novas sem CPF válido. */
  skippedWithoutCpf: number;
}

/** Frase para o usuário: "3 clientes e 5 apólices cadastrados, 2 apólices atualizadas". */
export function bookSyncMessage(r: BookSyncResultDto): string {
  const parts: string[] = [];
  if (r.policiesCreated) parts.push(`${r.policiesCreated} apólice(s) cadastrada(s)` + (r.clientsCreated ? ` (${r.clientsCreated} cliente(s) novo(s))` : ''));
  if (r.policiesUpdated) parts.push(`${r.policiesUpdated} apólice(s) atualizada(s)`);
  if (!parts.length) parts.push('Cadastro já estava em dia');
  const skipped: string[] = [];
  if (r.skippedWithoutNumber) skipped.push(`${r.skippedWithoutNumber} sem nº da apólice`);
  if (r.skippedWithoutCpf) skipped.push(`${r.skippedWithoutCpf} sem CPF válido`);
  return parts.join(', ') + '.' + (skipped.length ? ` Ficaram de fora: ${skipped.join(' e ')}.` : '');
}

export interface MonthTotalsDto {
  month: string;
  policies: number;
  premium: number;
  /** Nulo quando a planilha não traz comissão nem %. */
  commission: number | null;
  averageRate: number | null;
}

/** Mês importado e o anterior da mesma seguradora (nulo na primeira importação). */
export interface ImportTotalsDto {
  current: MonthTotalsDto;
  previous: MonthTotalsDto | null;
}

/** Linha da "tabela final" de uma importação: uma por apólice (coberturas da mesma proposta já unidas). */
export interface PortfolioRowDto {
  id: string;
  /** Nº da apólice ou, sem ele, "CPF 999.999.999-99 · dd/mm/aaaa". */
  displayId: string;
  policyNumber: string | null;
  holderName: string;
  /** 11 dígitos */
  holderCpf: string | null;
  /** Pode juntar coberturas: "VIDA INTEIRA + SAF FUNERAL". */
  productName: string | null;
  monthlyPremium: number | null;
  status: string | null;
  /** yyyy-MM-dd */
  startDate: string | null;
  city: string | null;
  /** yyyy-MM-01 */
  competence: string | null;
  /** Nº da parcela */
  installment: number | null;
  commissionAmount: number | null;
  /** 12 = 12% */
  commissionRate: number | null;
  /** Quantas linhas da planilha foram unidas nesta apólice (>= 1). */
  coverages: number;
  /** Linhas "Coluna: valor" separadas por \n. */
  extras: string | null;
  /** Cliente cadastrado com esse CPF. */
  clientId: string | null;
}
