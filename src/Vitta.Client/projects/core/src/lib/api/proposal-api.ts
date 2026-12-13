import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../config/api-config';
import { IdResponse } from '../models/common';
import {
  ProposalAcceptedDto, ProposalDto, ProposalLead, ProposalListItemDto, ProposalSentDto, ProposalSuggestionDto, ProposalTerms, PublicProposalDto,
} from '../models/proposal';

/** Propostas na área da Vitta (superadmin). */
@Injectable({ providedIn: 'root' })
export class ProposalApi {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${inject(API_BASE_URL)}/platform/proposals`;

  list(): Observable<ProposalListItemDto[]> {
    return this.http.get<ProposalListItemDto[]>(this.baseUrl);
  }

  get(id: string): Observable<ProposalDto> {
    return this.http.get<ProposalDto>(`${this.baseUrl}/${id}`);
  }

  suggest(lead: ProposalLead): Observable<ProposalSuggestionDto> {
    return this.http.post<ProposalSuggestionDto>(`${this.baseUrl}/suggest`, lead);
  }

  create(lead: ProposalLead, terms: ProposalTerms, validUntil: string | null): Observable<IdResponse> {
    return this.http.post<IdResponse>(this.baseUrl, { lead, terms, validUntil });
  }

  update(id: string, lead: ProposalLead, terms: ProposalTerms, validUntil: string | null): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/${id}`, { lead, terms, validUntil });
  }

  send(id: string, email: boolean): Observable<ProposalSentDto> {
    return this.http.post<ProposalSentDto>(`${this.baseUrl}/${id}/send`, { email });
  }

  accept(id: string): Observable<ProposalAcceptedDto> {
    return this.http.post<ProposalAcceptedDto>(`${this.baseUrl}/${id}/accept`, {});
  }

  decline(id: string, reason: string | null): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/decline`, { reason });
  }

  pdf(id: string): Observable<Blob> {
    return this.http.get(`${this.baseUrl}/${id}/pdf`, { responseType: 'blob' });
  }
}

/** Página pública da proposta (sem login). */
@Injectable({ providedIn: 'root' })
export class PublicProposalApi {
  private readonly http = inject(HttpClient);
  private readonly root = inject(API_BASE_URL);

  get(token: string, preview = false): Observable<PublicProposalDto> {
    const params = preview ? new HttpParams().set('preview', 'true') : undefined;
    return this.http.get<PublicProposalDto>(`${this.root}/public/proposals/${token}`, { params });
  }

  pdfUrl(token: string): string {
    return `${this.root}/public/proposals/${token}/pdf`;
  }

  accept(token: string, acceptTerms: boolean): Observable<ProposalAcceptedDto> {
    return this.http.post<ProposalAcceptedDto>(`${this.root}/public/proposals/${token}/accept`, { acceptTerms });
  }

  decline(token: string, reason: string | null): Observable<void> {
    return this.http.post<void>(`${this.root}/public/proposals/${token}/decline`, { reason });
  }
}
