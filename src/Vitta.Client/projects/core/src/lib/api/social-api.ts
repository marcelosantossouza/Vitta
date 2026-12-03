import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../config/api-config';
import { IdResponse } from '../models/common';
import {
  PostArtVariant, SocialAccountsDto, SocialConnectRequestDto, SocialNetwork, SocialPostDto, SocialPostInput, SocialSettingsDto,
  SocialSettingsInput,
} from '../models/social';

@Injectable({ providedIn: 'root' })
export class SocialApi {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${inject(API_BASE_URL)}/social`;

  getSettings(): Observable<SocialSettingsDto> {
    return this.http.get<SocialSettingsDto>(`${this.baseUrl}/settings`);
  }

  saveSettings(input: SocialSettingsInput): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/settings`, input);
  }

  getAccounts(): Observable<SocialAccountsDto> {
    return this.http.get<SocialAccountsDto>(`${this.baseUrl}/accounts`);
  }

  /** Devolve a URL de login da rede; o navegador vai para lá e volta para returnUrl. */
  connect(network: SocialNetwork, returnUrl: string): Observable<{ authorizeUrl: string }> {
    return this.http.post<{ authorizeUrl: string }>(`${this.baseUrl}/accounts/${network}/connect`, { returnUrl });
  }

  disconnect(network: SocialNetwork): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/accounts/${network}`);
  }

  getConnectRequest(id: string): Observable<SocialConnectRequestDto> {
    return this.http.get<SocialConnectRequestDto>(`${this.baseUrl}/accounts/requests/${id}`);
  }

  chooseConnectOption(id: string, optionId: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/accounts/requests/${id}`, { optionId });
  }

  /** Posts entre duas datas (ISO, UTC). */
  getPosts(from: string, to: string): Observable<SocialPostDto[]> {
    return this.http.get<SocialPostDto[]>(`${this.baseUrl}/posts`, { params: { from, to } });
  }

  getPost(id: string): Observable<SocialPostDto> {
    return this.http.get<SocialPostDto>(`${this.baseUrl}/posts/${id}`);
  }

  createPost(input: SocialPostInput): Observable<IdResponse> {
    return this.http.post<IdResponse>(`${this.baseUrl}/posts`, input);
  }

  updatePost(id: string, input: SocialPostInput): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/posts/${id}`, input);
  }

  /** Gera rascunhos com a IA a partir de "from" (yyyy-MM-dd) por N dias. Devolve os ids criados. */
  generate(from: string | null, days: number): Observable<string[]> {
    return this.http.post<string[]>(`${this.baseUrl}/posts/generate`, { from, days });
  }

  rewrite(id: string, instruction: string | null): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/posts/${id}/rewrite`, { instruction });
  }

  approve(id: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/posts/${id}/approve`, {});
  }

  unapprove(id: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/posts/${id}/unapprove`, {});
  }

  discard(id: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/posts/${id}/discard`, {});
  }

  retry(id: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/posts/${id}/retry`, {});
  }

  /** Arte do post (PNG). */
  art(id: string, variant: PostArtVariant): Observable<Blob> {
    return this.http.get(`${this.baseUrl}/posts/${id}/art/${variant}`, { responseType: 'blob' });
  }

  /** Prévia da arte enquanto o texto é digitado. */
  previewArt(headline: string, subtitle: string | null, topicLabel: string | null, variant: PostArtVariant): Observable<Blob> {
    return this.http.post(`${this.baseUrl}/art/preview`, { headline, subtitle, topicLabel, variant }, { responseType: 'blob' });
  }
}
