export type AiProviderId = 'anthropic' | 'groq';
export type AiProviderEnum = 'Anthropic' | 'Groq';
export type AiEffort = 'low' | 'medium' | 'high';

export interface AiModelOption {
  id: string;
  label: string;
  note: string;
}

export interface AiProviderInfo {
  id: AiProviderId;
  label: string;
  /** Chave deste provedor configurada no servidor de IA (.env). */
  configured: boolean;
  defaultModel: string;
  models: AiModelOption[];
}

/** O que a corretora vê da IA: fornecida pela Vitta, com os módulos do plano. */
export interface TenantAiInfoDto {
  /** Interruptor da corretora (ligado por padrão). */
  enabled: boolean;
  turnedOffAt: string | null;
  serviceOnline: boolean;
  modules: { module: import('./platform').TenantModule; label: string; enabled: boolean }[];
}

export interface AiSettingsInput {
  provider: AiProviderEnum;
  model: string;
  effort: AiEffort;
}

export interface AiConnectionTest {
  ok: boolean;
  provider: string;
  model: string;
  latencyMs: number | null;
  message: string;
}

export const AI_EFFORT_LABELS: Record<AiEffort, string> = {
  low: 'Baixo — mais rápido e barato',
  medium: 'Médio — recomendado',
  high: 'Alto — mais cuidadoso',
};

export function toAiProviderEnum(id: AiProviderId): AiProviderEnum {
  return id === 'groq' ? 'Groq' : 'Anthropic';
}

/** E-mail diário com o resumo da corretora. */
export interface NotificationSettingsDto {
  dailyEmailEnabled: boolean;
  recipients: string[];
  /** "HH:mm", horário de Brasília. */
  sendAt: string;
  lastSentOn: string | null;
  /** E-mail fornecido pela Vitta está funcionando. */
  emailConfigured: boolean;
  emailFrom: string | null;
  /** Análise da carteira com IA por e-mail aos administradores (semanal e depois de mudanças). */
  analysisEmailEnabled: boolean;
  /** Respostas dos clientes vão para este e-mail da corretora. */
  replyTo: string | null;
}

export interface NotificationSettingsInput {
  dailyEmailEnabled: boolean;
  recipients: string[];
  sendAt: string;
  analysisEmailEnabled?: boolean;
  replyTo?: string | null;
}

/** Página pública de captação (/simular). */
export interface LeadCaptureSettings {
  enabled: boolean;
  brokerName: string;
  headline: string;
  whatsApp: string | null;
}

export interface LeadPageDto extends LeadCaptureSettings {
  consentText: string;
}

export interface LeadRequest {
  name: string;
  phone: string;
  email: string | null;
  city: string | null;
  state: string | null;
  birthDate: string | null;
  interest: string | null;
  origin: string | null;
  consent: boolean;
  /** Campo invisível anti-robô: sempre vazio. */
  website: string | null;
}

export type MessageOccasion = 'Birthday' | 'Christmas' | 'NewYear';

/** E-mails automáticos para os clientes: aniversário, Natal e Ano Novo. */
export interface ClientMailSettingsDto {
  birthdayEnabled: boolean;
  christmasEnabled: boolean;
  newYearEnabled: boolean;
  christmasMessage: string;
  newYearMessage: string;
  /** O mesmo texto do WhatsApp; nulo = os textos do Vitta, que variam. */
  birthdayMessage: string | null;
  /** "HH:mm", horário de Brasília. */
  sendAt: string;
  /** Servidor de e-mail pronto; sem ele nada sai. */
  ready: boolean;
  clients: number;
  clientsWithEmail: number;
  sentLast30Days: number;
  failures: { clientId: string; name: string; email: string | null; at: string }[];
}

export type ClientMailSettingsInput = Pick<ClientMailSettingsDto,
  'birthdayEnabled' | 'christmasEnabled' | 'newYearEnabled' | 'christmasMessage' | 'newYearMessage' | 'sendAt'>;
