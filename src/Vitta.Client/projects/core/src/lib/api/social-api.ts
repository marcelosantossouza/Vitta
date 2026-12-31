import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../config/api-config';
import { IdResponse } from '../models/common';
import {
  BirthdayTextDto, PostArtVariant, PostQueueDto, SocialAccountsDto, SocialConnectRequestDto, SocialNetwork, SocialPhotoSearchDto, SocialPostDto, SocialPostInput,
  SocialSettingsDto, SocialSettingsInput, WhatsAppAgendaDto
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

  /** Post enviado só pelo WhatsApp volta a rascunho e o envio é zerado. */
  reopen(id: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/posts/${id}/reopen`, {});
  }

  /** Novo rascunho com o mesmo texto e a mesma foto. */
  duplicate(id: string): Observable<IdResponse> {
    return this.http.post<IdResponse>(`${this.baseUrl}/posts/${id}/duplicate`, {});
  }

  discard(id: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/posts/${id}/discard`, {});
  }

  retry(id: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/posts/${id}/retry`, {});
  }

  /** O corretor mandou o post pelo próprio WhatsApp. */
  markWhatsAppSent(id: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/posts/${id}/whatsapp-sent`, {});
  }

  /** Fila de clientes para mandar o post, um a um (#33). */
  postQueue(id: string, prospects = false): Observable<PostQueueDto> {
    return this.http.get<PostQueueDto>(`${this.baseUrl}/posts/${id}/queue`, { params: { prospects } });
  }

  markDelivery(id: string, clientId: string, skipped: boolean): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/posts/${id}/queue/${clientId}`, { skipped });
  }

  undoDelivery(id: string, clientId: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/posts/${id}/queue/${clientId}`);
  }

  /** Aniversariantes do período ("2026-12-01" a "2026-12-31", até 100 dias). */
  whatsAppAgenda(from: string, to: string): Observable<WhatsAppAgendaDto> {
    return this.http.get<WhatsAppAgendaDto>(`${this.baseUrl}/whatsapp/agenda`, { params: { from, to } });
  }

  /** Endereço secreto da agenda desta pessoa (.ics); path nulo = desligada. */
  calendarLink(): Observable<{ path: string | null }> {
    return this.http.get<{ path: string | null }>(`${this.baseUrl}/calendar`);
  }

  /** Cria o endereço; chamado de novo, troca (o anterior para de funcionar). */
  createCalendarLink(): Observable<{ path: string | null }> {
    return this.http.post<{ path: string | null }>(`${this.baseUrl}/calendar`, {});
  }

  removeCalendarLink(): Observable<{ path: string | null }> {
    return this.http.delete<{ path: string | null }>(`${this.baseUrl}/calendar`);
  }

  saveBirthdayMessage(message: string | null): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/whatsapp/message`, { message });
  }

  /**
   * shuffle 0 = foto escolhida para o cliente; 1, 2... = "Outra foto".
   * photo = foto escolhida no banco de imagens ("pixabay:123") ou "none" (só a cor da marca).
   */
  birthdayCard(clientId: string, shuffle = 0, photo: string | null = null): Observable<Blob> {
    return this.http.get(`${this.baseUrl}/whatsapp/birthdays/${clientId}/card`,
      { responseType: 'blob', params: photo ? { photo } : shuffle ? { shuffle } : {} });
  }

  /** Mensagem de aniversário nova escrita pela IA (avoid = modelos já mostrados, com {nome}). */
  birthdayText(clientId: string, instruction: string | null, avoid: string[]): Observable<BirthdayTextDto> {
    return this.http.post<BirthdayTextDto>(`${this.baseUrl}/whatsapp/birthdays/${clientId}/text`, { instruction, avoid });
  }

  /** Desfaz o registro do envio (teste): o aniversário volta a ficar pendente. */
  undoBirthdaySent(clientId: string, year: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/whatsapp/birthdays/${clientId}/sent`, { params: { year } });
  }

  markBirthdaySent(clientId: string, year: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/whatsapp/birthdays/${clientId}/sent`, { year });
  }

  setClientMessages(clientId: string, accepts: boolean): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/whatsapp/clients/${clientId}/messages`, { accepts });
  }

  /** Arte do post (PNG). */
  art(id: string, variant: PostArtVariant): Observable<Blob> {
    return this.http.get(`${this.baseUrl}/posts/${id}/art/${variant}`, { responseType: 'blob' });
  }

  /** Prévia da arte enquanto o texto é digitado (com a foto do post, se houver). */
  previewArt(headline: string, subtitle: string | null, topicLabel: string | null, variant: PostArtVariant, postId: string | null = null): Observable<Blob> {
    return this.http.post(`${this.baseUrl}/art/preview`, { headline, subtitle, topicLabel, variant, postId }, { responseType: 'blob' });
  }

  /** Opções de foto: sem `q`, usa a sugestão da IA para o post. */
  searchPhotos(postId: string | null, q: string | null, page = 1): Observable<SocialPhotoSearchDto> {
    const params: Record<string, string> = { page: String(page) };
    if (postId) {
      params['postId'] = postId;
    }
    if (q) {
      params['q'] = q;
    }
    return this.http.get<SocialPhotoSearchDto>(`${this.baseUrl}/photos`, { params });
  }

  setPhoto(id: string, photoRef: string): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/posts/${id}/photo`, { photoRef });
  }

  removePhoto(id: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/posts/${id}/photo`);
  }
}
