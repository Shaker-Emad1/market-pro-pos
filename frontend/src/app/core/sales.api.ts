import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { PagedResult } from './products.api';
import { PaymentMethod, PaymentSplitDto } from './pos.api';

export interface SaleListRow {
  id: string;
  invoiceNumber: string;
  saleDate: string;
  subTotal: number;
  discountAmount: number;
  taxAmount: number;
  total: number;
  paidAmount: number;
  changeAmount: number;
  dueAmount: number;
  returnedAmount: number;
  isCancelled: boolean;
  paymentMethod: PaymentMethod;
  customerName?: string;
  payments: PaymentSplitDto[];
}

export interface SaleLineDetail {
  id: string;
  productId: string;
  productName: string;
  quantity: number;
  unitPrice: number;
  discountAmount: number;
  taxRate: number;
  lineTotal: number;
  returnedQuantity: number;
}

export interface SaleReturnLine {
  saleItemId: string;
  productName: string;
  quantity: number;
  refundAmount: number;
}

export interface SaleReturn {
  id: string;
  returnNumber: string;
  returnedAt: string;
  refundAmount: number;
  reason?: string;
  isFullCancel: boolean;
  items: SaleReturnLine[];
}

export interface SaleDetail {
  id: string;
  invoiceNumber: string;
  saleDate: string;
  subTotal: number;
  discountAmount: number;
  taxAmount: number;
  total: number;
  paidAmount: number;
  changeAmount: number;
  dueAmount: number;
  returnedAmount: number;
  isCancelled: boolean;
  cancelledAt?: string;
  paymentMethod: PaymentMethod;
  cashierName: string;
  customerName?: string;
  notes?: string;
  items: SaleLineDetail[];
  payments: PaymentSplitDto[];
  returns: SaleReturn[];
}

export interface ReturnResult {
  returnId: string;
  returnNumber: string;
  returnedAt: string;
  refundAmount: number;
  cashRefund: number;
  debtOffset: number;
  saleId: string;
  invoiceNumber: string;
  saleReturnedAmount: number;
  saleDueAmount: number;
  saleIsCancelled: boolean;
  items: SaleReturnLine[];
}

@Injectable({ providedIn: 'root' })
export class SalesApi {
  private http = inject(HttpClient);
  private base = `${environment.apiUrl}/pos/sales`;

  list(params: { from?: string; to?: string; search?: string; page: number; pageSize: number }): Observable<PagedResult<SaleListRow>> {
    return this.http.get<PagedResult<SaleListRow>>(this.base, { params: params as any });
  }

  get(id: string): Observable<SaleDetail> {
    return this.http.get<SaleDetail>(`${this.base}/${id}`);
  }

  returnItems(id: string, items: { saleItemId: string; quantity: number }[], reason?: string): Observable<ReturnResult> {
    return this.http.post<ReturnResult>(`${this.base}/${id}/returns`, { items, reason });
  }

  cancel(id: string, reason?: string): Observable<ReturnResult> {
    return this.http.post<ReturnResult>(`${this.base}/${id}/cancel`, { reason });
  }
}
