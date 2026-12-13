import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../config/api-config';
import { BrandDto } from '../models/brand';

/** Marca da corretora: cor e logo (todos os usuarios leem; administradores salvam). */
@Injectable({ providedIn: 'root' })
export class BrandApi {
  private readonly http = inject(HttpClient);
  private readonly root = inject(API_BASE_URL);

  get(): Observable<BrandDto> {
    return this.http.get<BrandDto>(`${this.root}/brand`);
  }

  /** Logo da propria corretora (a rota exige login, entao vem como arquivo e vira URL local). */
  logo(): Observable<Blob> {
    return this.http.get(`${this.root}/brand/logo`, { responseType: 'blob' });
  }

  save(color: string): Observable<void> {
    return this.http.put<void>(`${this.root}/settings/brand`, { color });
  }

  /** "Agora nao": mantem a cor e para de perguntar no primeiro acesso. */
  keep(): Observable<void> {
    return this.http.put<void>(`${this.root}/settings/brand`, { keep: true });
  }

  uploadLogo(file: Blob): Observable<void> {
    const form = new FormData();
    form.append('file', file, 'logo.img');
    return this.http.put<void>(`${this.root}/settings/site/images/logo`, form);
  }
}
