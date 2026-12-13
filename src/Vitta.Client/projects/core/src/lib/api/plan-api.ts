import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../config/api-config';
import { MyPlanDto } from '../models/plan';

/** "Meu plano" da corretora (administradores). */
@Injectable({ providedIn: 'root' })
export class PlanApi {
  private readonly http = inject(HttpClient);
  private readonly root = inject(API_BASE_URL);

  mine(): Observable<MyPlanDto> {
    return this.http.get<MyPlanDto>(`${this.root}/my-plan`);
  }
}
