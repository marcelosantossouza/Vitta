import { TenantModule, TenantStatus } from './platform';

/** Planos da Vitta (#18). */
export type PlanTier = 'Small' | 'Medium' | 'Large';
export type AnalysisFrequency = 'Monthly' | 'Weekly';
export type BillingCycle = 'Monthly' | 'Annual';

export const PLAN_TIERS: PlanTier[] = ['Small', 'Medium', 'Large'];
export const ANALYSIS_FREQUENCY_LABELS: Record<AnalysisFrequency, string> = { Monthly: 'mensal', Weekly: 'semanal' };
export const BILLING_CYCLE_LABELS: Record<BillingCycle, string> = { Monthly: 'Mensal', Annual: 'Anual' };

export interface PlanDefinition {
  tier: PlanTier;
  name: string;
  /** Nulo = sem limite. */
  maxPolicies: number | null;
  includedUsers: number;
  monthlyPrice: number;
  extraUserPrice: number;
  setupFee: number;
  analysisFrequency: AnalysisFrequency;
  modules: TenantModule[];
  tagline: string | null;
}

export interface PlanCatalog {
  plans: PlanDefinition[];
  trialDays: number;
  annualMonthsCharged: number;
  founderTier: PlanTier;
  founderPrice: number;
  founderMonths: number;
  overLimitMonths: number;
}

export interface PlanCatalogDto {
  catalog: PlanCatalog;
  modules: { module: TenantModule; label: string }[];
  customized: boolean;
}

export interface PlanPrice {
  tier: PlanTier;
  base: number;
  users: number;
  extraUsers: number;
  extraUserPrice: number;
  extraUsersTotal: number;
  monthly: number;
  annualTotal: number;
  annualPerMonth: number;
  setupFee: number;
  founder: boolean;
}

export interface PlanMonthDto {
  month: string;
  activePolicies: number;
  users: number;
  overLimit: boolean;
}

export interface TenantPlanDto {
  tier: PlanTier | null;
  name: string | null;
  cycle: BillingCycle;
  status: TenantStatus;
  inTrial: boolean;
  trialExpired: boolean;
  trialEndsAt: string | null;
  trialDaysLeft: number | null;
  activePolicies: number;
  users: number;
  maxPolicies: number | null;
  includedUsers: number | null;
  analysisFrequency: AnalysisFrequency;
  price: PlanPrice | null;
  founderPrice: number | null;
  founderUntil: string | null;
  overLimitMonths: number;
  /** Passou do limite pelos meses das regras: aviso e sugestão (sem bloquear). */
  warning: boolean;
  suggestedTier: PlanTier;
  suggestedName: string;
  history: PlanMonthDto[];
}

export interface PlanOptionDto {
  plan: PlanDefinition;
  price: PlanPrice;
  moduleLabels: string[];
  current: boolean;
  suggested: boolean;
}

export interface MyPlanDto {
  status: TenantPlanDto;
  options: PlanOptionDto[];
  annualMonthsCharged: number;
  trialDays: number;
  moduleLabels: string[];
}

export interface UpdateTenantPlanRequest {
  tier: PlanTier;
  cycle: BillingCycle;
  trialEndsAt: string | null;
  /** Preço de fundador (nulo = sem). */
  founder: number | null;
  founderUntil: string | null;
  applyModules: boolean;
}

const brl = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' });
const brlRound = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL', maximumFractionDigits: 0 });

/** R$ 117 (sem centavos quando inteiro) ou R$ 117,50. */
export function formatBrl(value: number): string {
  return Number.isInteger(value) ? brlRound.format(value) : brl.format(value);
}

/** Limite de apólices legível: "até 300" ou "acima de 1.500". */
export function policyLimitLabel(plan: PlanDefinition, previous?: PlanDefinition | null): string {
  if (plan.maxPolicies != null) return `até ${plan.maxPolicies.toLocaleString('pt-BR')} apólices ativas`;
  return previous?.maxPolicies != null ? `acima de ${previous.maxPolicies.toLocaleString('pt-BR')} apólices ativas` : 'apólices ilimitadas';
}
