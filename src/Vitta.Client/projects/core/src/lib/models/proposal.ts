import { BillingCycle, PlanDefinition, PlanTier } from './plan';

/** Propostas comerciais da Vitta (#21). */
export type ProposalStatus = 'Draft' | 'Sent' | 'Viewed' | 'Accepted' | 'Declined';

export const PROPOSAL_STATUS_LABELS: Record<ProposalStatus, string> = {
  Draft: 'Rascunho',
  Sent: 'Enviada',
  Viewed: 'Vista',
  Accepted: 'Aceita',
  Declined: 'Recusada',
};

export interface ProposalLead {
  brokerName: string;
  contactName: string;
  email: string;
  phone: string | null;
  activePolicies: number;
  users: number;
  insurers: string | null;
  wantsAi: boolean;
  wantsSocial: boolean;
}

export interface ProposalTerms {
  tier: PlanTier;
  cycle: BillingCycle;
  monthlyPrice: number;
  extraUsers: number;
  extraUserPrice: number;
  setupFee: number;
  founder: boolean;
  founderMonths: number;
  annualMonthsCharged: number;
  trialDays: number;
  notes: string | null;
}

export interface ProposalSuggestionDto {
  classifiedTier: PlanTier;
  classifiedName: string;
  terms: ProposalTerms;
  planName: string;
  reasons: string[];
}

export interface ProposalListItemDto {
  id: string;
  number: string;
  brokerName: string;
  contactName: string;
  email: string;
  phone: string | null;
  tier: PlanTier;
  planName: string;
  cycle: BillingCycle;
  monthlyTotal: number;
  founder: boolean;
  status: ProposalStatus;
  expired: boolean;
  validUntil: string;
  createdAt: string;
  sentAt: string | null;
  viewedAt: string | null;
  decidedAt: string | null;
  tenantId: string | null;
}

export interface ProposalDto {
  item: ProposalListItemDto;
  lead: ProposalLead;
  terms: ProposalTerms;
  declineReason: string | null;
  link: string;
  whatsAppText: string;
  createdBy: string;
  emailConfigured: boolean;
}

export interface ProposalSentDto {
  emailed: boolean;
  link: string;
  whatsAppText: string;
}

export interface ProposalAcceptedDto {
  tenantId: string;
  slug: string;
  adminEmail: string;
  temporaryPassword: string | null;
  emailed: boolean;
}

export interface PublicProposalDto {
  number: string;
  brokerName: string;
  contactName: string;
  plan: PlanDefinition;
  terms: ProposalTerms;
  moduleLabels: string[];
  policyLimit: string;
  validUntil: string;
  issuedOn: string;
  status: ProposalStatus;
  expired: boolean;
  activePolicies: number;
  users: number;
  monthlyTotal: number;
  annualTotal: number;
}

export function proposalTotals(t: ProposalTerms): { monthly: number; annual: number } {
  const monthly = t.monthlyPrice + t.extraUsers * t.extraUserPrice;
  return { monthly, annual: monthly * t.annualMonthsCharged };
}
