import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { PagedResult } from './products.api';

export interface CashExpense {
  id: string;
  amount: number;
  reason: string;
  createdAt: string;
}

export interface Shift {
  id: string;
  openedAt: string;
  closedAt?: string;
  status: 'Open' | 'Closed';
  openingCash: number;
  cashSales: number;
  cashRefunds: number;
  cashExpenses: number;
  expectedCash: number;
  countedCash: number;
  variance: number;
  invoiceCount: number;
  totalSales: number;
  notes?: string;
  expenses: CashExpense[];
}

@Injectable({ providedIn: 'root' })
export class ShiftsApi {
  private http = inject(HttpClient);
  private base = `${environment.apiUrl}/shifts`;

  current(): Observable<Shift | null> {
    return this.http.get<Shift | null>(`${this.base}/current`);
  }

  open(openingCash: number, notes?: string): Observable<Shift> {
    return this.http.post<Shift>(`${this.base}/open`, { openingCash, notes });
  }

  addExpense(id: string, amount: number, reason: string): Observable<CashExpense> {
    return this.http.post<CashExpense>(`${this.base}/${id}/expenses`, { amount, reason });
  }

  close(id: string, countedCash: number, notes?: string): Observable<Shift> {
    return this.http.post<Shift>(`${this.base}/${id}/close`, { countedCash, notes });
  }

  history(page: number, pageSize: number): Observable<PagedResult<Shift>> {
    return this.http.get<PagedResult<Shift>>(this.base, { params: { page, pageSize } as any });
  }
}
