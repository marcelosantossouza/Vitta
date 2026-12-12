import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../config/api-config';
import { PortfolioAnalysisDto, PortfolioAnalysisListItemDto } from '../models/portfolio-metrics';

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

  /** Gera agora; com sendEmail, manda aos administradores. */
  generate(sendEmail: boolean): Observable<PortfolioAnalysisDto> {
    return this.http.post<PortfolioAnalysisDto>(this.baseUrl, { sendEmail });
  }
}
