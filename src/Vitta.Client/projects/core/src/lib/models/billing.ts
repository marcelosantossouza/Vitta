import { BillingCycle, PlanTier } from './plan';

/** Cobrança das assinaturas (#19). */
export type BillingMode = 'Disabled' | 'Simulated' | 'Sandbox' | 'Production';
export type PaymentMethod = 'Undefined' | 'Pix' | 'Boleto' | 'CreditCard';
export type SubscriptionStatus = 'Active' | 'Overdue' | 'Canceled';
export type InvoiceStatus = 'Pending' | 'Paid' | 'Overdue' | 'Canceled' | 'Refunded';
export type InvoiceKind = 'Subscription' | 'Setup';
export type BillingState = 'None' | 'Ok' | 'Warning' | 'ReadOnly' | 'Canceled';

export const PAYMENT_METHOD_LABELS: Record<PaymentMethod, string> = {
  Undefined: 'A corretora escolhe na hora',
  Pix: 'Pix',
  Boleto: 'Boleto',
  CreditCard: 'Cartão de crédito',
};

export const INVOICE_STATUS_LABELS: Record<InvoiceStatus, string> = {
  Pending: 'Em aberto',
  Paid: 'Paga',
  Overdue: 'Vencida',
  Canceled: 'Cancelada',
  Refunded: 'Estornada',
};

export const BILLING_STATE_LABELS: Record<BillingState, string> = {
  None: 'Sem assinatura',
  Ok: 'Em dia',
  Warning: 'Pagamento em atraso',
  ReadOnly: 'Só leitura (atraso)',
  Canceled: 'Cancelada',
};

export const BILLING_MODE_LABELS: Record<BillingMode, string> = {
  Disabled: 'Desligada (sem chave do Asaas)',
  Simulated: 'Simulada (desenvolvimento)',
  Sandbox: 'Asaas sandbox (testes)',
  Production: 'Asaas produção',
};

export interface InvoiceDto {
  id: string;
  kind: InvoiceKind;
  description: string;
  amount: number;
  dueDate: string;
  status: InvoiceStatus;
  method: PaymentMethod;
  paidAt: string | null;
  payUrl: string | null;
  serviceInvoiceUrl: string | null;
}

export interface SubscriptionDto {
  method: PaymentMethod;
  methodLabel: string;
  cycle: BillingCycle;
  amount: number;
  monthlyEquivalent: number;
  status: SubscriptionStatus;
  state: BillingState;
  nextDueDate: string | null;
  overdueSince: string | null;
  daysOverdue: number;
  readOnlyInDays: number | null;
  startedAt: string;
  canceledAt: string | null;
  cancelReason: string | null;
  taxId: string;
  gateway: string;
}

export interface BillingQuoteDto {
  tier: PlanTier;
  planName: string;
  cycle: BillingCycle;
  amount: number;
  setupFee: number;
  founder: boolean;
  firstDueDate: string;
}

export interface BillingDto {
  mode: BillingMode;
  gateway: string;
  enabled: boolean;
  subscription: SubscriptionDto | null;
  invoices: InvoiceDto[];
  quote: BillingQuoteDto;
  readOnlyAfterDays: number;
}

export interface BillingSettings {
  readOnlyAfterDays: number;
  serviceInvoiceEnabled: boolean;
  serviceDescription: string | null;
  municipalServiceCode: string | null;
  issRate: number;
  serviceInvoiceNotes: string | null;
}

export interface FinanceTenantDto {
  tenantId: string;
  tenantName: string;
  status: SubscriptionStatus;
  state: BillingState;
  amount: number;
  cycle: BillingCycle;
  daysOverdue: number;
  overdueAmount: number;
  nextDueDate: string | null;
  canceledAt: string | null;
  cancelReason: string | null;
  adminPhone: string | null;
}

export interface FinanceInvoiceDto {
  id: string;
  tenantId: string;
  tenantName: string;
  description: string;
  amount: number;
  dueDate: string;
  status: InvoiceStatus;
  paidAt: string | null;
}

export interface FinanceDto {
  mode: BillingMode;
  gateway: string;
  webhookConfigured: boolean;
  webhookUrl: string | null;
  mrr: number;
  activeSubscriptions: number;
  receivedThisMonth: number;
  openAmount: number;
  overdueAmount: number;
  delinquent: FinanceTenantDto[];
  canceled: FinanceTenantDto[];
  subscriptions: FinanceTenantDto[];
  months: { month: string; received: number }[];
  recentInvoices: FinanceInvoiceDto[];
  settings: BillingSettings;
}

export interface StartBillingInput {
  method: PaymentMethod;
  taxId: string;
  setupFee?: number | null;
  firstDueDate?: string | null;
}

/** CPF (11) ou CNPJ (14) com dígito verificador. */
export function validTaxId(value: string): boolean {
  const d = value.replace(/\D/g, '');
  if (!(d.length === 11 || d.length === 14) || /^(\d)\1+$/.test(d)) return false;
  const n = d.split('').map(Number);
  if (d.length === 11) {
    const dig = (len: number) => {
      let s = 0;
      for (let i = 0; i < len; i++) s += n[i] * (len + 1 - i);
      const r = (s * 10) % 11;
      return r === 10 ? 0 : r;
    };
    return dig(9) === n[9] && dig(10) === n[10];
  }
  const dig = (len: number) => {
    const w = len === 12 ? [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2] : [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
    let s = 0;
    for (let i = 0; i < len; i++) s += n[i] * w[i];
    const r = s % 11;
    return r < 2 ? 0 : 11 - r;
  };
  return dig(12) === n[12] && dig(13) === n[13];
}
