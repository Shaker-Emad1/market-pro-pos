import { Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { SalesApi, SaleDetail, SaleListRow } from '../../core/sales.api';
import { ToastService } from '../../core/toast.service';
import { StoreService } from '../../core/store.service';

@Component({
  selector: 'mp-sales',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
  <div class="page">
    <header class="head">
      <div>
        <h1>الفواتير والمرتجعات</h1>
        <p class="text-muted">كل فاتورة صادرة، مع إمكانية استرجاع صنف أو إلغاء الفاتورة بالكامل.</p>
      </div>
      <div class="filters">
        <input class="input" type="date" [(ngModel)]="from" (change)="load(1)" />
        <input class="input" type="date" [(ngModel)]="to" (change)="load(1)" />
        <input class="input" placeholder="رقم الفاتورة أو اسم العميل" [(ngModel)]="search" (keyup.enter)="load(1)" />
        <button class="btn" (click)="load(1)">بحث</button>
      </div>
    </header>

    <div class="card">
      <table class="tbl">
        <thead>
          <tr>
            <th>الفاتورة</th><th>التاريخ</th><th>العميل</th><th>الإجمالي</th>
            <th>المدفوع</th><th>آجل</th><th>مرتجع</th><th>الحالة</th><th></th>
          </tr>
        </thead>
        <tbody>
          <tr *ngFor="let s of rows()" [class.cancelled]="s.isCancelled">
            <td dir="ltr" class="mono">{{ s.invoiceNumber }}</td>
            <td>{{ s.saleDate | date:'dd/MM HH:mm' }}</td>
            <td>{{ s.customerName || 'عميل نقدي' }}</td>
            <td dir="ltr">{{ s.total | number:'1.2-2' }}</td>
            <td dir="ltr">{{ s.paidAmount | number:'1.2-2' }}</td>
            <td dir="ltr" [class.warn]="s.dueAmount > 0">{{ s.dueAmount | number:'1.2-2' }}</td>
            <td dir="ltr" [class.warn]="s.returnedAmount > 0">{{ s.returnedAmount | number:'1.2-2' }}</td>
            <td>
              <span class="badge" [class.red]="s.isCancelled" [class.amber]="!s.isCancelled && s.dueAmount > 0">
                {{ s.isCancelled ? 'ملغاة' : (s.dueAmount > 0 ? 'آجل' : 'مدفوعة') }}
              </span>
            </td>
            <td><button class="btn sm" (click)="open(s.id)">فتح</button></td>
          </tr>
          <tr *ngIf="rows().length === 0">
            <td colspan="9" class="empty">لا توجد فواتير في الفترة المحددة</td>
          </tr>
        </tbody>
      </table>
      <div class="pager">
        <button class="btn sm" [disabled]="page() <= 1" (click)="load(page() - 1)">السابق</button>
        <span class="text-muted">صفحة {{ page() }} من {{ totalPages() || 1 }} — {{ total() }} فاتورة</span>
        <button class="btn sm" [disabled]="page() >= totalPages()" (click)="load(page() + 1)">التالي</button>
      </div>
    </div>

    <!-- detail -->
    <div class="modal" *ngIf="detail() as d" (click)="detail.set(null)">
      <div class="sheet" (click)="$event.stopPropagation()">
        <div class="sheet-head">
          <div>
            <h2 dir="ltr">{{ d.invoiceNumber }}</h2>
            <p class="text-muted">{{ d.saleDate | date:'dd/MM/yyyy HH:mm' }} — {{ d.cashierName }}</p>
          </div>
          <button class="btn ghost" (click)="detail.set(null)">إغلاق</button>
        </div>

        <div class="totals-row">
          <div><span class="text-muted">المجموع</span><b dir="ltr">{{ d.subTotal | number:'1.2-2' }}</b></div>
          <div><span class="text-muted">الضريبة</span><b dir="ltr">{{ d.taxAmount | number:'1.2-2' }}</b></div>
          <div><span class="text-muted">خصم</span><b dir="ltr">{{ d.discountAmount | number:'1.2-2' }}</b></div>
          <div><span class="text-muted">الإجمالي</span><b dir="ltr">{{ d.total | number:'1.2-2' }}</b></div>
          <div><span class="text-muted">آجل</span><b dir="ltr">{{ d.dueAmount | number:'1.2-2' }}</b></div>
          <div><span class="text-muted">مرتجع</span><b dir="ltr">{{ d.returnedAmount | number:'1.2-2' }}</b></div>
        </div>

        <table class="tbl compact">
          <thead>
            <tr><th>الصنف</th><th>الكمية</th><th>السعر</th><th>الإجمالي</th><th>مرتجع</th><th>استرجاع</th></tr>
          </thead>
          <tbody>
            <tr *ngFor="let i of d.items">
              <td>{{ i.productName }}</td>
              <td dir="ltr">{{ i.quantity | number:'1.0-3' }}</td>
              <td dir="ltr">{{ i.unitPrice | number:'1.2-2' }}</td>
              <td dir="ltr">{{ i.lineTotal | number:'1.2-2' }}</td>
              <td dir="ltr">{{ i.returnedQuantity | number:'1.0-3' }}</td>
              <td>
                <input class="input sm" type="number" min="0" dir="ltr"
                       [max]="i.quantity - i.returnedQuantity"
                       [disabled]="d.isCancelled || i.returnedQuantity >= i.quantity"
                       [ngModel]="returnQty()[i.id] || 0"
                       (ngModelChange)="setReturnQty(i.id, +$event || 0)" />
              </td>
            </tr>
          </tbody>
        </table>

        <div class="sheet-actions" *ngIf="!d.isCancelled">
          <input class="input" placeholder="سبب الاسترجاع (اختياري)" [(ngModel)]="reason" />
          <button class="btn primary" [disabled]="busy()" (click)="submitReturn()">تنفيذ الاسترجاع</button>
          <button class="btn danger" [disabled]="busy()" (click)="cancelSale()">إلغاء الفاتورة بالكامل</button>
        </div>
        <p class="badge red" *ngIf="d.isCancelled">الفاتورة ملغاة</p>

        <div class="returns" *ngIf="d.returns.length">
          <h3>المرتجعات على الفاتورة</h3>
          <div class="ret" *ngFor="let r of d.returns">
            <b dir="ltr">{{ r.returnNumber }}</b>
            <span class="text-muted">{{ r.returnedAt | date:'dd/MM HH:mm' }}</span>
            <span dir="ltr">استُرد {{ r.refundAmount | number:'1.2-2' }}</span>
            <span class="text-muted">{{ r.reason }}</span>
          </div>
        </div>
      </div>
    </div>
  </div>
  `,
  styles: [`
    .page { display: flex; flex-direction: column; gap: 16px; padding: 22px; }
    .head { display: flex; justify-content: space-between; align-items: flex-end; gap: 16px; flex-wrap: wrap; }
    h1 { font-size: 22px; margin: 0 0 4px; }
    .filters { display: flex; gap: 8px; flex-wrap: wrap; }
    .tbl { width: 100%; border-collapse: collapse; font-size: 13.5px; }
    .tbl th { text-align: right; padding: 10px 12px; color: var(--muted); font-weight: 600; border-bottom: 1px solid var(--border); }
    .tbl td { padding: 10px 12px; border-bottom: 1px solid rgba(31,45,77,.55); }
    .tbl.compact td, .tbl.compact th { padding: 7px 8px; font-size: 13px; }
    .mono { font-variant-numeric: tabular-nums; }
    tr.cancelled td { opacity: .55; text-decoration: line-through; }
    .warn { color: var(--accent); }
    .badge.red { background: rgba(239,68,68,.16); color: #FCA5A5; }
    .badge.amber { background: rgba(245,158,11,.16); color: #FCD34D; }
    .pager { display: flex; align-items: center; justify-content: space-between; padding: 12px; }
    .empty { text-align: center; color: var(--muted); padding: 26px; }
    .modal { position: fixed; inset: 0; background: rgba(4,8,18,.72); display: grid; place-items: center; z-index: 50; padding: 18px; }
    .sheet { width: min(860px, 100%); max-height: 88vh; overflow: auto; background: linear-gradient(180deg, var(--surface), var(--surface-2)); border: 1px solid var(--border); border-radius: var(--radius-lg); padding: 18px; }
    .sheet-head { display: flex; justify-content: space-between; align-items: flex-start; margin-bottom: 12px; }
    .totals-row { display: grid; grid-template-columns: repeat(6, 1fr); gap: 8px; margin-bottom: 14px; }
    .totals-row > div { background: var(--surface-3); border-radius: 12px; padding: 8px 10px; display: flex; flex-direction: column; gap: 4px; font-size: 12.5px; }
    .sheet-actions { display: flex; gap: 8px; margin-top: 14px; flex-wrap: wrap; align-items: center; }
    .returns { margin-top: 16px; }
    .ret { display: flex; gap: 10px; align-items: center; font-size: 13px; padding: 6px 0; border-bottom: 1px dashed var(--border); }
    @media (max-width: 720px) {
      .totals-row { grid-template-columns: repeat(2, 1fr); }
      .page { padding: 14px; }
      .tbl { font-size: 12.5px; }
    }
  `]
})
export class SalesComponent implements OnInit {
  private api = inject(SalesApi);
  private toast = inject(ToastService);
  protected store = inject(StoreService);

  rows = signal<SaleListRow[]>([]);
  page = signal(1);
  totalPages = signal(1);
  total = signal(0);
  detail = signal<SaleDetail | null>(null);
  returnQty = signal<Record<string, number>>({});
  busy = signal(false);

  from = new Date(Date.now() - 6 * 864e5).toISOString().slice(0, 10);
  to = new Date().toISOString().slice(0, 10);
  search = '';
  reason = '';

  ngOnInit() { this.load(1); }

  load(page: number) {
    this.page.set(page);
    this.api.list(cleanParams({ from: this.from, to: this.to, search: this.search, page, pageSize: 25 }) as any).subscribe({
      next: r => {
        this.rows.set(r.items);
        this.total.set(r.totalCount);
        this.totalPages.set(r.totalPages);
      },
      error: () => this.toast.error('تعذر تحميل الفواتير')
    });
  }

  open(id: string) {
    this.returnQty.set({});
    this.reason = '';
    this.api.get(id).subscribe({ next: d => this.detail.set(d), error: () => this.toast.error('تعذر تحميل الفاتورة') });
  }

  setReturnQty(itemId: string, qty: number) {
    this.returnQty.update(m => ({ ...m, [itemId]: Math.max(0, qty) }));
  }

  submitReturn() {
    const d = this.detail();
    if (!d) return;
    const items = Object.entries(this.returnQty())
      .filter(([, q]) => q > 0)
      .map(([saleItemId, quantity]) => ({ saleItemId, quantity }));

    if (items.length === 0) { this.toast.warn('حدد كمية للاسترجاع'); return; }

    this.busy.set(true);
    this.api.returnItems(d.id, items, this.reason || undefined).subscribe({
      next: r => {
        this.busy.set(false);
        this.toast.success(`تم الاسترجاع ${r.returnNumber} — استُرد ${r.refundAmount}`, 'تم');
        this.open(d.id);
        this.load(this.page());
      },
      error: (e) => { this.busy.set(false); this.toast.error(e?.error?.error || 'تعذر تنفيذ الاسترجاع'); }
    });
  }

  cancelSale() {
    const d = this.detail();
    if (!d) return;
    this.busy.set(true);
    this.api.cancel(d.id, this.reason || 'إلغاء فاتورة').subscribe({
      next: () => { this.busy.set(false); this.toast.success('تم إلغاء الفاتورة وإرجاع البضاعة', 'تم'); this.open(d.id); this.load(this.page()); },
      error: (e) => { this.busy.set(false); this.toast.error(e?.error?.error || 'تعذر إلغاء الفاتورة'); }
    });
  }
}

function cleanParams(obj: Record<string, any>): Record<string, any> {
  const out: Record<string, any> = {};
  for (const [k, v] of Object.entries(obj)) {
    if (v !== undefined && v !== null && v !== '') out[k] = v;
  }
  return out;
}
