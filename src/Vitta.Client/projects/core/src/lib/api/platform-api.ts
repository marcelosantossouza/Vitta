import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../config/api-config';
import { IdResponse } from '../models/common';
import { CreateTenantRequest, TenantListItemDto } from '../models/platform';

/** Corretoras (só a equipe da Vitta). */
@Injectable({ providedIn: 'root' })
export class PlatformApi {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${inject(API_BASE_URL)}/platform/tenants`;

  list(): Observable<TenantListItemDto[]> {
    return this.http.get<TenantListItemDto[]>(this.baseUrl);
  }

  create(request: CreateTenantRequest): Observable<IdResponse> {
    return this.http.post<IdResponse>(this.baseUrl, request);
  }

  rename(id: string, name: string): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/${id}`, { name });
  }

  setActive(id: string, active: boolean): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/${active ? 'activate' : 'deactivate'}`, {});
  }
}
