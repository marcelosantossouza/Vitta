export interface InsurerDto {
  id: string;
  code: string;
  name: string;
  isActive?: boolean;
  /** Logo cadastrado pela Vitta (nulo = sem logo). */
  logoUrl?: string | null;
}

export interface CreateInsurerRequest {
  code: string;
  name: string;
}
