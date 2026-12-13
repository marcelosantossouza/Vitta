import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../config/api-config';
import { LoginResponse } from '../models/auth';
import { IdResponse } from '../models/common';
import { ImportFieldDto, ImportTemplateKind, SpreadsheetAnalysisDto } from '../models/import-template';
import { InsurerDto } from '../models/insurer';
import {
  AiChoiceRequest, AnnouncementDto, AnnouncementRequest, AuditEntryDto, CreateTenantRequest, LibraryTemplateDto,
  LibraryTemplateRequest, PlatformAiDto, PlatformDashboardDto, PlatformEmailDto, PlatformHealthDto, PlatformSocialDto,
  TeamMemberDto, TenantDetailDto, TenantListItemDto, UpdateTenantRequest, UsageReportDto,
} from '../models/platform';
import { AiConnectionTest, AiSettingsInput } from '../models/settings';
import { PlanCatalog, PlanCatalogDto, TenantPlanDto, UpdateTenantPlanRequest } from '../models/plan';

/** Área da Vitta (só a equipe da Vitta / superadmin). */
@Injectable({ providedIn: 'root' })
export class PlatformApi {
  private readonly http = inject(HttpClient);
  private readonly root = inject(API_BASE_URL);
  private readonly baseUrl = `${this.root}/platform`;

  // ---------- Visão geral ----------
  dashboard(): Observable<PlatformDashboardDto> {
    return this.http.get<PlatformDashboardDto>(`${this.baseUrl}/dashboard`);
  }

  health(): Observable<PlatformHealthDto> {
    return this.http.get<PlatformHealthDto>(`${this.baseUrl}/health`);
  }

  /** Consumo por corretora no mês ("yyyy-MM-01"; vazio = mês atual). */
  usage(month?: string): Observable<UsageReportDto> {
    const params = month ? new HttpParams().set('month', month) : undefined;
    return this.http.get<UsageReportDto>(`${this.baseUrl}/usage`, { params });
  }

  audit(tenantId?: string): Observable<AuditEntryDto[]> {
    const params = tenantId ? new HttpParams().set('tenantId', tenantId) : undefined;
    return this.http.get<AuditEntryDto[]>(`${this.baseUrl}/audit`, { params });
  }

  // ---------- Corretoras ----------
  list(): Observable<TenantListItemDto[]> {
    return this.http.get<TenantListItemDto[]>(`${this.baseUrl}/tenants`);
  }

  create(request: CreateTenantRequest): Observable<IdResponse> {
    return this.http.post<IdResponse>(`${this.baseUrl}/tenants`, request);
  }

  detail(id: string): Observable<TenantDetailDto> {
    return this.http.get<TenantDetailDto>(`${this.baseUrl}/tenants/${id}`);
  }

  update(id: string, request: UpdateTenantRequest): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/tenants/${id}`, request);
  }

  setActive(id: string, active: boolean): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/tenants/${id}/${active ? 'activate' : 'deactivate'}`, {});
  }

  /** Exceção de IA da corretora; tudo nulo = volta ao padrão da Vitta. */
  setTenantAi(id: string, request: AiChoiceRequest): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/tenants/${id}/ai`, request);
  }

  resetUserPassword(tenantId: string, userId: string, temporaryPassword: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/tenants/${tenantId}/users/${userId}/reset-password`, { temporaryPassword });
  }

  setUserActive(tenantId: string, userId: string, active: boolean): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/tenants/${tenantId}/users/${userId}/${active ? 'activate' : 'deactivate'}`, {});
  }

  plans(): Observable<PlanCatalogDto> {
    return this.http.get<PlanCatalogDto>(`${this.baseUrl}/plans`);
  }

  savePlans(catalog: PlanCatalog): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/plans`, catalog);
  }

  tenantPlan(id: string): Observable<TenantPlanDto> {
    return this.http.get<TenantPlanDto>(`${this.baseUrl}/tenants/${id}/plan`);
  }

  saveTenantPlan(id: string, request: UpdateTenantPlanRequest): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/tenants/${id}/plan`, request);
  }

  setBrand(id: string, color: string): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/tenants/${id}/brand`, { color });
  }

  tenantLogo(id: string): Observable<Blob> {
    return this.http.get(`${this.baseUrl}/tenants/${id}/logo`, { responseType: 'blob' });
  }

  uploadTenantLogo(id: string, file: Blob): Observable<void> {
    const form = new FormData();
    form.append('file', file, 'logo.img');
    return this.http.put<void>(`${this.baseUrl}/tenants/${id}/logo`, form);
  }

  deleteTenantLogo(id: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/tenants/${id}/logo`);
  }

  /** Entrar como a corretora (suporte): sessão curta de administrador, com motivo registrado. */
  enterSupport(id: string, reason: string): Observable<LoginResponse> {
    return this.http.post<LoginResponse>(`${this.baseUrl}/tenants/${id}/support`, { reason });
  }

  // ---------- IA ----------
  ai(): Observable<PlatformAiDto> {
    return this.http.get<PlatformAiDto>(`${this.baseUrl}/ai`);
  }

  saveAi(request: AiChoiceRequest): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/ai`, request);
  }

  testAi(request: AiSettingsInput): Observable<AiConnectionTest> {
    return this.http.post<AiConnectionTest>(`${this.baseUrl}/ai/test`, request);
  }

  // ---------- E-mail e redes ----------
  email(): Observable<PlatformEmailDto> {
    return this.http.get<PlatformEmailDto>(`${this.baseUrl}/email`);
  }

  saveEmail(fromName: string | null): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/email`, { fromName });
  }

  testEmail(to: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/email/test`, { to });
  }

  social(): Observable<PlatformSocialDto> {
    return this.http.get<PlatformSocialDto>(`${this.baseUrl}/social`);
  }

  saveSocial(request: { simulated: boolean | null; metaAppMode: string | null; notes: string | null }): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/social`, request);
  }

  // ---------- Equipe ----------
  team(): Observable<TeamMemberDto[]> {
    return this.http.get<TeamMemberDto[]>(`${this.baseUrl}/team`);
  }

  invite(request: { name: string; email: string; temporaryPassword: string }): Observable<IdResponse> {
    return this.http.post<IdResponse>(`${this.baseUrl}/team`, request);
  }

  setTeamActive(id: string, active: boolean): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/team/${id}/${active ? 'activate' : 'deactivate'}`, {});
  }

  resetTeamPassword(id: string, temporaryPassword: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/team/${id}/reset-password`, { temporaryPassword });
  }

  // ---------- Comunicados ----------
  announcements(): Observable<AnnouncementDto[]> {
    return this.http.get<AnnouncementDto[]>(`${this.baseUrl}/announcements`);
  }

  announce(request: AnnouncementRequest): Observable<AnnouncementDto> {
    return this.http.post<AnnouncementDto>(`${this.baseUrl}/announcements`, request);
  }

  hideAnnouncement(id: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/announcements/${id}/hide`, {});
  }

  // ---------- Seguradoras ----------
  insurers(): Observable<InsurerDto[]> {
    return this.http.get<InsurerDto[]>(`${this.baseUrl}/insurers`);
  }

  updateInsurer(id: string, request: { name: string; isActive: boolean }): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/insurers/${id}`, request);
  }

  uploadInsurerLogo(id: string, file: Blob): Observable<void> {
    const form = new FormData();
    form.append('file', file, 'logo.img');
    return this.http.put<void>(`${this.baseUrl}/insurers/${id}/logo`, form);
  }

  deleteInsurerLogo(id: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/insurers/${id}/logo`);
  }

  // ---------- Biblioteca de modelos de planilha ----------
  templates(kind?: ImportTemplateKind): Observable<LibraryTemplateDto[]> {
    const params = kind ? new HttpParams().set('kind', kind) : undefined;
    return this.http.get<LibraryTemplateDto[]>(`${this.baseUrl}/templates`, { params });
  }

  template(id: string): Observable<LibraryTemplateDto> {
    return this.http.get<LibraryTemplateDto>(`${this.baseUrl}/templates/${id}`);
  }

  createTemplate(request: LibraryTemplateRequest): Observable<IdResponse> {
    return this.http.post<IdResponse>(`${this.baseUrl}/templates`, request);
  }

  updateTemplate(id: string, request: LibraryTemplateRequest): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/templates/${id}`, request);
  }

  setTemplateActive(id: string, active: boolean): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/templates/${id}/${active ? 'activate' : 'deactivate'}`, {});
  }

  deleteTemplate(id: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/templates/${id}`);
  }

  templateFields(kind: ImportTemplateKind): Observable<ImportFieldDto[]> {
    return this.http.get<ImportFieldDto[]>(`${this.baseUrl}/templates/fields`, { params: new HttpParams().set('kind', kind) });
  }

  analyzeTemplate(file: File, kind: ImportTemplateKind, sheetName?: string | null): Observable<SpreadsheetAnalysisDto> {
    const form = new FormData();
    form.append('file', file, file.name);
    form.append('kind', kind);
    if (sheetName) form.append('sheetName', sheetName);
    return this.http.post<SpreadsheetAnalysisDto>(`${this.baseUrl}/templates/analyze`, form);
  }
}

/** Rotas da área da Vitta que a corretora também usa: comunicados e sair do suporte. */
@Injectable({ providedIn: 'root' })
export class PlatformSharedApi {
  private readonly http = inject(HttpClient);
  private readonly root = inject(API_BASE_URL);

  announcements(): Observable<AnnouncementDto[]> {
    return this.http.get<AnnouncementDto[]>(`${this.root}/announcements`);
  }

  exitSupport(): Observable<void> {
    return this.http.post<void>(`${this.root}/support/exit`, {});
  }
}
