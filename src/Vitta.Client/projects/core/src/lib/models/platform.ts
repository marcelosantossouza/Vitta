/** Corretora (tela da equipe da Vitta). */
export interface TenantListItemDto {
  id: string;
  name: string;
  /** Endereço: slug.dominio-da-vitta. Não muda depois de criado. */
  slug: string;
  isActive: boolean;
  createdAt: string;
  userCount: number;
}

/** Nova corretora + primeiro administrador (senha provisória). */
export interface CreateTenantRequest {
  name: string;
  slug: string;
  adminName: string;
  adminEmail: string;
  adminPassword: string;
}
