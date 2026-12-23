import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { PagedResult } from './products.api';

export interface Supplier {
  id: string;
  name: string;
  phone?: string;
  email?: string;
  notes?: string;
  balance: number;
  purchaseCount: number;
  totalPurchased: number;
}

export interface PurchaseListRow {
  id: string;
  invoiceNumber: string;
  invoiceDate: string;
  supplierName: string;
  subTotal: number;
  discountAmount: number;
  total: number;
  paidAmount: number;
  remainingAmount: number;
  itemCount: number;
}

export interface PurchaseLine {
  productId: string;
  productName: string;
  quantity: number;
  unitCost: number;
  lineTotal: number;
}

export interface PurchaseDetail {
  id: string;
  invoiceNumber: string;
  invoiceDate: string;
  supplierId: string;
  supplierName: string;
  supplierReference?: string;
  notes?: string;
  subTotal: number;
  discountAmount: number;
  total: number;
  paidAmount: number;
  remainingAmount: number;
  items: PurchaseLine[];
}

export interface CreatePurchaseLine {
  productId: string;
  quantity: number;
  unitCost: number;
}

export interface CreatePurchase {
  supplierId: string;
  supplierReference?: string;
  discountAmount: number;
  paidAmount: number;
  notes?: string;
  items: CreatePurchaseLine[];
}

@Injectable({ providedIn: 'root' })
export class PurchasingApi {
  private http = inject(HttpClient);
  private base = environment.apiUrl;

  suppliers(params: { search?: string; hasBalance?: boolean; page: number; pageSize: number }): Observable<PagedResult<Supplier>> {
    return this.http.get<PagedResult<Supplier>>(`${this.base}/suppliers`, { params: params as any });
  }

  createSupplier(body: { name: string; phone?: string; email?: string; notes?: string; balance: number }): Observable<Supplier> {
    return this.http.post<Supplier>(`${this.base}/suppliers`, body);
  }

  updateSupplier(id: string, body: { name: string; phone?: string; email?: string; notes?: string }): Observable<Supplier> {
    return this.http.put<Supplier>(`${this.base}/suppliers/${id}`, body);
  }

  deleteSupplier(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/suppliers/${id}`);
  }

  paySupplier(id: string, amount: number, notes?: string): Observable<Supplier> {
    return this.http.post<Supplier>(`${this.base}/suppliers/${id}/pay`, { amount, notes });
  }

  purchases(params: { from?: string; to?: string; supplierId?: string; page: number; pageSize: number }): Observable<PagedResult<PurchaseListRow>> {
    return this.http.get<PagedResult<PurchaseListRow>>(`${this.base}/purchases`, { params: params as any });
  }

  purchase(id: string): Observable<PurchaseDetail> {
    return this.http.get<PurchaseDetail>(`${this.base}/purchases/${id}`);
  }

  createPurchase(body: CreatePurchase): Observable<PurchaseDetail> {
    return this.http.post<PurchaseDetail>(`${this.base}/purchases`, body);
  }
}
