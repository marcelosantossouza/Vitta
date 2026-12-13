import { PlanDefinition, PlanTier } from './plan';

/** Pronto para vender (#20): preços públicos, cadastro, termos (LGPD) e conta. */
export interface PublicPlanDto {
  plan: PlanDefinition;
  moduleLabels: string[];
  policyLimit: string;
  annualTotal: number;
}

export interface PublicPlansDto {
  plans: PublicPlanDto[];
  trialDays: number;
  annualMonthsCharged: number;
  founderTier: PlanTier;
  founderPrice: number;
  founderMonths: number;
}

export interface SignupInput {
  brokerName: string;
  adminName: string;
  email: string;
  phone: string | null;
  password: string;
  activePolicies: number;
  users: number;
  acceptTerms: boolean;
  /** Campo escondido contra robôs (sempre vazio). */
  website: string | null;
}

export interface LegalStatusDto {
  version: string;
  needsAcceptance: boolean;
  acceptedAt: string | null;
  acceptedBy: string | null;
  canceledAt: string | null;
}

/** Versão vigente dos termos, da privacidade e do acordo de dados (igual à da API). */
export const LEGAL_VERSION = '2026-12-13';
export const LEGAL_VERSION_LABEL = '13/12/2026';
