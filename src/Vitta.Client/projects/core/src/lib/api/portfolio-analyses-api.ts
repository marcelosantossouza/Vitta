import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../config/api-config';
import { PortfolioAnalysisDto, PortfolioAnalysisListItemDto, PortfolioMetricsDto } from '../models/portfolio-metrics';

/** Análises da carteira com IA (só administradores). */
@Injectable({ providedIn: 'root' })
export class PortfolioAnalysesApi {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${inject(API_BASE_URL)}/portfolio/analyses`;

  list(): Observable<PortfolioAnalysisListItemDto[]> {
    return this.http.get<PortfolioAnalysisListItemDto[]>(this.baseUrl);
  }

  get(id: string): Observable<PortfolioAnalysisDto> {
    return this.http.get<PortfolioAnalysisDto>(`${this.baseUrl}/${id}`);
  }

  /** Envia agora uma análise já gerada: aos administradores e/ou a outros e-mails. */
  send(id: string, toAdmins: boolean, extraRecipients: string[]): Observable<PortfolioAnalysisDto> {
    return this.http.post<PortfolioAnalysisDto>(`${this.baseUrl}/${id}/send`, { toAdmins, extraRecipients });
  }

  /** Gera agora; com sendEmail, manda aos administradores. */
  generate(sendEmail: boolean): Observable<PortfolioAnalysisDto> {
    return this.http.post<PortfolioAnalysisDto>(this.baseUrl, { sendEmail });
  }
}

/** Números da carteira para o Dashboard (seguradora nula = todas; 6 ou 12 meses). */
@Injectable({ providedIn: 'root' })
export class PortfolioMetricsApi {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${inject(API_BASE_URL)}/portfolio/metrics`;

  get(insurerId: string | null, months: 6 | 12): Observable<PortfolioMetricsDto> {
    let params = new HttpParams().set('months', months);
    if (insurerId) params = params.set('insurerId', insurerId);
    return this.http.get<PortfolioMetricsDto>(this.baseUrl, { params });
  }
}
