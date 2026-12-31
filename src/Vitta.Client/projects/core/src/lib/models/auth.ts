/** Perfis de acesso (iguais aos da API). SuperAdmin = equipe da Vitta, sem corretora. */
export type UserRole = 'Admin' | 'Broker' | 'Assistant' | 'SuperAdmin';

/** Perfis que uma corretora pode dar aos seus usuários. */
export type TenantRole = Exclude<UserRole, 'SuperAdmin'>;
export const TENANT_ROLES: TenantRole[] = ['Admin', 'Broker', 'Assistant'];

export const USER_ROLE_LABELS: Record<UserRole, string> = {
  Admin: 'Administrador',
  Broker: 'Corretor',
  Assistant: 'Assistente',
  SuperAdmin: 'Equipe Vitta',
};

export const USER_ROLE_HINTS: Record<UserRole, string> = {
  Admin: 'Tudo, inclusive usuários e Configurações.',
  Broker: 'Dia a dia completo: clientes, apólices, importações e prospecção (inclusive excluir).',
  Assistant: 'Vê e cadastra; não exclui nem acessa Configurações.',
  SuperAdmin: 'Cadastra corretoras e seguradoras; não vê os dados das corretoras.',
};

export interface UserDto {
  id: string;
  name: string;
  email: string;
  role: UserRole;
  /** Senha provisória: precisa trocar antes de usar o sistema. */
  mustChangePassword: boolean;
  /** Corretora do usuário (nula para a equipe da Vitta). */
  tenantName?: string | null;
  /** Módulos de IA do plano da corretora (teste grátis = todos). */
  modules?: import('./platform').TenantModule[] | null;
  /** Equipe da Vitta dentro da corretora (modo suporte). */
  support?: boolean;
  tenantSlug?: string | null;
  tenantStatus?: import('./platform').TenantStatus | null;
  /** A corretora desligou a IA em Configurações: os módulos de IA do plano ficam parados. */
  aiTurnedOff?: boolean;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface LoginResponse {
  accessToken: string;
  expiresAt: string;
  user: UserDto;
}

export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
}

/** Linha da tela de usuários (só administradores). */
export interface UserListItemDto {
  id: string;
  name: string;
  email: string;
  role: UserRole;
  isActive: boolean;
  mustChangePassword: boolean;
  lastLoginAt: string | null;
  /** O próprio usuário logado (não pode mudar o próprio perfil nem se desativar). */
  isMe: boolean;
  /** Celular com DDD, só dígitos (WhatsApp). */
  phone?: string | null;
}

export interface CreateUserRequest {
  name: string;
  email: string;
  role: UserRole;
  temporaryPassword: string;
  phone?: string | null;
}

export interface UpdateUserRequest {
  name: string;
  role: UserRole;
  /** Vazio apaga. */
  phone?: string | null;
}

export const MIN_PASSWORD_LENGTH = 8;
