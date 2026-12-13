import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../config/api-config';
import { LegalStatusDto, PublicPlansDto } from '../models/account';

/** Preços públicos, termos e conta da corretora (exportar e cancelar). O cadastro fica no AuthService (já entra logado). */
@Injectable({ providedIn: 'root' })
export class AccountApi {
  private readonly http = inject(HttpClient);
  private readonly root = inject(API_BASE_URL);

  publicPlans(): Observable<PublicPlansDto> {
    return this.http.get<PublicPlansDto>(`${this.root}/public/plans`);
  }

  legalStatus(): Observable<LegalStatusDto> {
    return this.http.get<LegalStatusDto>(`${this.root}/legal/status`);
  }

  acceptLegal(): Observable<void> {
    return this.http.post<void>(`${this.root}/legal/accept`, {});
  }

  exportData(): Observable<Blob> {
    return this.http.get(`${this.root}/account/export`, { responseType: 'blob' });
  }

  cancel(reason: string | null, confirmName: string): Observable<void> {
    return this.http.post<void>(`${this.root}/account/cancel`, { reason, confirmName });
  }

  reactivateTenant(id: string): Observable<void> {
    return this.http.post<void>(`${this.root}/platform/tenants/${id}/reactivate`, {});
  }
}
