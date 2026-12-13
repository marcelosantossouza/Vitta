import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { API_BASE_URL } from '../config/api-config';
import { BillingDto, BillingSettings, FinanceDto, InvoiceStatus, StartBillingInput } from '../models/billing';

/** Assinatura e faturas: da própria corretora (Meu plano) e, para a equipe da Vitta, de qualquer corretora e o financeiro. */
@Injectable({ providedIn: 'root' })
export class BillingApi {
  private readonly http = inject(HttpClient);
  private readonly root = inject(API_BASE_URL);

  mine(): Observable<BillingDto> {
    return this.http.get<BillingDto>(`${this.root}/my-plan/billing`);
  }

  startMine(input: StartBillingInput): Observable<BillingDto> {
    return this.http.post<BillingDto>(`${this.root}/my-plan/billing/start`, input);
  }

  ofTenant(id: string): Observable<BillingDto> {
    return this.http.get<BillingDto>(`${this.root}/platform/tenants/${id}/billing`);
  }

  startTenant(id: string, input: StartBillingInput): Observable<BillingDto> {
    return this.http.post<BillingDto>(`${this.root}/platform/tenants/${id}/billing/start`, input);
  }

  cancelTenant(id: string, reason: string | null): Observable<void> {
    return this.http.post<void>(`${this.root}/platform/tenants/${id}/billing/cancel`, { reason });
  }

  finance(): Observable<FinanceDto> {
    return this.http.get<FinanceDto>(`${this.root}/platform/finance`);
  }

  saveSettings(settings: BillingSettings): Observable<void> {
    return this.http.put<void>(`${this.root}/platform/finance/settings`, settings);
  }

  simulate(invoiceId: string, status: InvoiceStatus): Observable<void> {
    return this.http.post<void>(`${this.root}/platform/finance/invoices/${invoiceId}/simulate`, { status });
  }
}
