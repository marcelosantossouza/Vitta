import { ColumnMapping, ImportTemplateKind } from './import-template';
import { UserRole } from './auth';
import { AiProviderEnum, AiProviderInfo } from './settings';
import { BrandDto } from './brand';
import type { PlanTier, TenantPlanDto } from './plan';

/** Situação da corretora: teste grátis libera todos os módulos; suspensa não entra (nenhum dado é apagado). */
export type TenantStatus = 'Active' | 'Trial' | 'Suspended';
export const TENANT_STATUS_LABELS: Record<TenantStatus, string> = { Active: 'Ativa', Trial: 'Teste grátis', Suspended: 'Suspensa' };

/** Módulos de IA vendidos por plano (#11). */
export type TenantModule = 'PortfolioAi' | 'SocialAi' | 'SpreadsheetAi' | 'Growth';
export const TENANT_MODULE_LABELS: Record<TenantModule, string> = {
  PortfolioAi: 'Análise da carteira com IA',
  SocialAi: 'Redes sociais com IA',
  SpreadsheetAi: 'Leitura de planilhas com IA',
  Growth: 'Prospecção, indicações e captação',
};
export const ALL_TENANT_MODULES: TenantModule[] = ['PortfolioAi', 'SpreadsheetAi', 'Growth', 'SocialAi'];

/** Corretora (tela da equipe da Vitta). */
export interface TenantListItemDto {
  id: string;
  name: string;
  /** Endereço: slug.dominio-da-vitta. */
  slug: string;
  status: TenantStatus;
  isActive: boolean;
  createdAt: string;
  userCount: number;
  lastAccessAt: string | null;
  /** Dias sem ninguém entrar (nulo = nunca entrou). */
  idleDays: number | null;
  /** Domínio próprio do site da corretora. */
  domain: string | null;
  adminName: string | null;
  adminEmail: string | null;
  adminPhone: string | null;
  modules: TenantModule[];
  plan: PlanTier | null;
  planName: string | null;
  trialEndsAt: string | null;
  trialDaysLeft: number | null;
  /** Acima do limite de apólices pelos meses das regras. */
  planWarning: boolean;
  activePolicies: number;
  /** Conta cancelada pela própria corretora (#20): só leitura, nada apagado. */
  canceledAt?: string | null;
  cancelReason?: string | null;
  /** A corretora desligou a IA do Vitta. */
  aiTurnedOffAt?: string | null;
}

/** Nova corretora + primeiro administrador (senha provisória). */
export interface CreateTenantRequest {
  name: string;
  slug: string;
  adminName: string;
  adminEmail: string;
  adminPassword: string;
  status?: TenantStatus;
  /** Cor da marca escolhida no cadastro (vazia = o administrador escolhe no primeiro acesso). */
  brandColor?: string | null;
  plan?: PlanTier;
}

export interface UpdateTenantRequest {
  name: string;
  slug: string;
  status: TenantStatus;
  domain: string | null;
  primaryAdminUserId: string | null;
  modules: TenantModule[];
}

export interface TenantUserDto {
  id: string;
  name: string;
  email: string;
  phone: string | null;
  role: UserRole;
  isActive: boolean;
  mustChangePassword: boolean;
  lastLoginAt: string | null;
  isPrimary: boolean;
}

export interface TenantBookNumbers {
  clients: number;
  activePolicies: number;
  policies: number;
  prospects: number;
  imports: number;
  lastImportAt: string | null;
}

export interface TenantSetupStatus {
  insurersWithImports: number;
  templates: number;
  siteEnabled: boolean;
  siteHasSusep: boolean;
  notificationRecipients: number;
  socialAccounts: number;
  leadPageEnabled: boolean;
}

export interface AiChoiceDto {
  provider: string;
  model: string;
  effort: string;
}

export interface UsageItemDto {
  metric: string;
  label: string;
  count: number;
  inputTokens: number;
  outputTokens: number;
}

export interface TenantUsageDto {
  tenantId: string | null;
  tenantName: string;
  aiCalls: number;
  inputTokens: number;
  outputTokens: number;
  emails: number;
  items: UsageItemDto[];
}

export interface UsageReportDto {
  month: string;
  tenants: TenantUsageDto[];
  aiCalls: number;
  inputTokens: number;
  outputTokens: number;
  emails: number;
}

export interface AuditEntryDto {
  id: string;
  at: string;
  actorEmail: string;
  action: string;
  tenantId: string | null;
  tenantName: string | null;
  details: string | null;
}

export interface TenantDetailDto {
  tenant: TenantListItemDto;
  /** Endereço padrão slug.dominio (nulo se o domínio da Vitta não está configurado). */
  defaultHost: string | null;
  users: TenantUserDto[];
  book: TenantBookNumbers;
  setup: TenantSetupStatus;
  usage: TenantUsageDto;
  /** Exceção de IA desta corretora (nula = usa o padrão da Vitta). */
  ai: AiChoiceDto | null;
  allModules: { module: TenantModule; label: string }[];
  audit: AuditEntryDto[];
  brand: BrandDto | null;
  plan: TenantPlanDto | null;
}

export interface TenantActivity {
  imports: number;
  policiesCreated: number;
  analyses: number;
  aiPosts: number;
}

export interface DashboardTenantDto {
  id: string;
  name: string;
  status: TenantStatus;
  lastAccessAt: string | null;
  idleDays: number | null;
  activity: TenantActivity;
  aiCalls: number;
  emails: number;
}

export interface PlatformDashboardDto {
  active: number;
  trial: number;
  suspended: number;
  newThisMonth: number;
  users: number;
  idleTenants: DashboardTenantDto[];
  last30Days: TenantActivity;
  aiCallsThisMonth: number;
  aiTokensThisMonth: number;
  emailsThisMonth: number;
  tenants: DashboardTenantDto[];
}

export type HealthStatus = 'ok' | 'warn' | 'error' | 'off';

export interface HealthCheckDto {
  key: string;
  label: string;
  status: HealthStatus;
  detail: string;
}

export interface BackupStatus {
  configured: boolean;
  lastBackupAt: string | null;
  lastBackupBytes: number | null;
  files: number;
  lastRestoreTestAt: string | null;
  lastRestoreTestOk: boolean | null;
  lastRestoreTestMessage: string | null;
}

export interface JobStatus {
  job: string;
  lastRunAt: string | null;
  lastErrorAt: string | null;
  recentErrors: { at: string; message: string }[];
}

export interface PlatformHealthDto {
  checkedAt: string;
  checks: HealthCheckDto[];
  backup: BackupStatus;
  jobs: JobStatus[];
}

export interface PlatformAiDto {
  /** Escolha salva pela Vitta (nula = padrão do serviço de IA). */
  default: AiChoiceDto | null;
  effective: AiChoiceDto | null;
  serviceOnline: boolean;
  providers: AiProviderInfo[];
  overrides: { tenantId: string; tenantName: string; choice: AiChoiceDto }[];
}

export interface AiChoiceRequest {
  provider: AiProviderEnum | null;
  model: string | null;
  effort: string | null;
}

export interface PlatformEmailDto {
  configured: boolean;
  host: string | null;
  port: number;
  username: string | null;
  from: string | null;
  fromName: string;
  fromNameOverride: string | null;
  ssl: boolean;
  appUrl: string | null;
  sentThisMonth: number;
}

export interface PlatformSocialDto {
  tokenKey: boolean;
  publicUrl: boolean;
  publicBaseUrl: string | null;
  callbackMeta: string;
  callbackGoogle: string;
  metaConfigured: boolean;
  googleConfigured: boolean;
  photosConfigured: boolean;
  /** "Pixabay" ou "Pexels" (nulo = sem chave). */
  photosProvider?: string | null;
  configDryRun: boolean;
  simulatedOverride: boolean | null;
  simulated: boolean;
  metaAppMode: string | null;
  notes: string | null;
  connectedAccounts: Record<string, number>;
}

export interface TeamMemberDto {
  id: string;
  name: string;
  email: string;
  isActive: boolean;
  mustChangePassword: boolean;
  lastLoginAt: string | null;
  isMe: boolean;
}

export interface AnnouncementDto {
  id: string;
  title: string;
  body: string;
  showInApp: boolean;
  showUntil: string | null;
  emailsSent: number;
  createdBy: string;
  createdAt: string;
  visible: boolean;
}

export interface AnnouncementRequest {
  title: string;
  body: string;
  showInApp: boolean;
  showUntil: string | null;
  sendEmail: boolean;
}

/** Modelo de planilha da biblioteca da Vitta (por seguradora): as corretoras usam ou copiam. */
export interface LibraryTemplateDto {
  id: string;
  name: string;
  kind: ImportTemplateKind;
  insurerId: string | null;
  insurerName: string | null;
  sheetName: string | null;
  headerRow: number;
  columns: ColumnMapping[];
  notes: string | null;
  isActive: boolean;
  createdAt: string;
  updatedAt: string | null;
}

export interface LibraryTemplateRequest {
  name: string;
  kind: ImportTemplateKind;
  insurerId?: string | null;
  sheetName?: string | null;
  headerRow: number;
  columns: ColumnMapping[];
  notes: string | null;
}

/** Ações da auditoria em português. */
export const AUDIT_ACTION_LABELS: Record<string, string> = {
  'tenant.create': 'Corretora criada',
  'tenant.update': 'Corretora alterada',
  'tenant.activate': 'Corretora reativada',
  'tenant.suspend': 'Corretora suspensa',
  'tenant.brand': 'Cor da marca alterada',
  'tenant.plan': 'Plano alterado',
  'plans.update': 'Planos e preços alterados',
  'proposal.create': 'Proposta criada',
  'proposal.update': 'Proposta alterada',
  'proposal.send': 'Proposta enviada',
  'proposal.accept': 'Proposta aceita (corretora criada)',
  'proposal.decline': 'Proposta recusada',
  'billing.start': 'Assinatura ativada',
  'billing.cancel': 'Assinatura cancelada',
  'billing.paid': 'Pagamento recebido',
  'billing.overdue': 'Fatura vencida',
  'billing.invoice': 'Fatura cancelada/estornada',
  'billing.amount': 'Valor da assinatura ajustado',
  'billing.nf': 'Nota fiscal emitida',
  'billing.nf_error': 'Nota fiscal não emitida',
  'billing.settings': 'Regras da cobrança alteradas',
  'tenant.signup': 'Cadastro pelo site',
  'legal.accept': 'Termos aceitos',
  'account.export': 'Dados exportados',
  'account.cancel': 'Conta cancelada pela corretora',
  'account.reactivate': 'Conta reativada',
  'tenant.logo': 'Logo da corretora alterado',
  'ai.tenant': 'IA da corretora alterada',
  'user.reset-password': 'Senha de usuário redefinida',
  'user.activate': 'Usuário reativado',
  'user.deactivate': 'Usuário desativado',
  'support.enter': 'Entrou como a corretora',
  'support.exit': 'Saiu do modo suporte',
  'ai.default': 'IA padrão alterada',
  'email.update': 'E-mail da plataforma alterado',
  'email.test': 'E-mail de teste enviado',
  'social.update': 'Redes sociais alteradas',
  'team.invite': 'Pessoa adicionada à equipe',
  'team.activate': 'Pessoa da equipe reativada',
  'team.deactivate': 'Pessoa da equipe desativada',
  'team.reset-password': 'Senha da equipe redefinida',
  'announcement.create': 'Comunicado publicado',
  'announcement.hide': 'Comunicado retirado',
  'insurer.update': 'Seguradora alterada',
  'insurer.logo': 'Logo de seguradora alterado',
  'library.create': 'Modelo da biblioteca criado',
  'library.update': 'Modelo da biblioteca alterado',
  'library.activate': 'Modelo da biblioteca ativado',
  'library.deactivate': 'Modelo da biblioteca desativado',
  'library.delete': 'Modelo da biblioteca excluído',
};
