import { Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { PurchasingApi, PurchaseListRow, Supplier } from '../../core/purchasing.api';
import { PosApi, PosProduct } from '../../core/pos.api';
import { ToastService } from '../../core/toast.service';
import { StoreService } from '../../core/store.service';

interface DraftLine { product: PosProduct; quantity: number; unitCost: number; }

@Component({
  selector: 'mp-purchases',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
  <div class="page">
    <header class="head">
      <div>
        <h1>فواتير الشراء (التوريد)</h1>
        <p class="text-muted">كل فاتورة شراء بتزيد المخزون وبتحدّث متوسط التكلفة وبتزوّد رصيد المورد.</p>
      </div>
      <div class="filters">
        <button class="btn primary" (click)="startNew()">فاتورة شراء جديدة</button>
      </div>
    </header>

    <div class="card">
      <table class="tbl">
        <thead><tr><th>الفاتورة</th><th>التاريخ</th><th>المورد</th><th>الأصناف</th><th>الإجمالي</th><th>المدفوع</th><th>المتبقي</th></tr></thead>
        <tbody>
          <tr *ngFor="let p of rows()">
            <td dir="ltr" class="mono">{{ p.invoiceNumber }}</td>
            <td>{{ p.invoiceDate | date:'dd/MM HH:mm' }}</td>
            <td>{{ p.supplierName }}</td>
            <td dir="ltr">{{ p.itemCount }}</td>
            <td dir="ltr">{{ p.total | number:'1.2-2' }}</td>
            <td dir="ltr">{{ p.paidAmount | number:'1.2-2' }}</td>
            <td dir="ltr" [class.warn]="p.remainingAmount > 0">{{ p.remainingAmount | number:'1.2-2' }}</td>
          </tr>
          <tr *ngIf="rows().length === 0"><td colspan="7" class="empty">لا توجد فواتير شراء بعد</td></tr>
        </tbody>
      </table>
    </div>

    <div class="modal" *ngIf="open()" (click)="close()">
      <div class="sheet" (click)="$event.stopPropagation()">
        <div class="sheet-head">
          <h2>فاتورة شراء جديدة</h2>
          <button class="btn ghost" (click)="close()">إغلاق</button>
        </div>

        <div class="grid2">
          <label>المورد
            <select class="input" [(ngModel)]="supplierId">
              <option value="">— اختر مورداً —</option>
              <option *ngFor="let s of suppliers()" [value]="s.id">{{ s.name }}</option>
            </select>
          </label>
          <label>مرجع المورد (اختياري) <input class="input" [(ngModel)]="supplierReference" /></label>
        </div>

        <div class="addline">
          <input class="input" placeholder="ابحث عن صنف لإضافته" [(ngModel)]="term" (keyup.enter)="search()" />
          <button class="btn" (click)="search()">بحث</button>
        </div>
        <div class="results" *ngIf="found().length">
          <button class="chip" *ngFor="let p of found()" (click)="addLine(p)">
            {{ p.nameAr }} <span class="text-muted" dir="ltr">{{ p.stockQty | number:'1.0-3' }}</span>
          </button>
        </div>

        <table class="tbl compact" *ngIf="lines().length">
          <thead><tr><th>الصنف</th><th>الكمية</th><th>تكلفة الوحدة</th><th>الإجمالي</th><th></th></tr></thead>
          <tbody>
            <tr *ngFor="let l of lines(); let i = index">
              <td>{{ l.product.nameAr }}</td>
              <td><input class="input sm" type="number" min="0" dir="ltr" [ngModel]="l.quantity" (ngModelChange)="setQty(i, $event)" /></td>
              <td><input class="input sm" type="number" min="0" dir="ltr" [ngModel]="l.unitCost" (ngModelChange)="setCost(i, $event)" /></td>
              <td dir="ltr">{{ l.quantity * l.unitCost | number:'1.2-2' }}</td>
              <td><button class="btn sm ghost" (click)="removeLine(i)">حذف</button></td>
            </tr>
          </tbody>
        </table>

        <div class="grid2">
          <label>خصم على الفاتورة <input class="input" type="number" min="0" dir="ltr" [(ngModel)]="discount" /></label>
          <label>المدفوع للمورد <input class="input" type="number" min="0" dir="ltr" [(ngModel)]="paid" /></label>
        </div>
        <label class="full">ملاحظات <input class="input" [(ngModel)]="notes" /></label>

        <div class="summary">
          <span>المجموع <b dir="ltr">{{ subTotal() | number:'1.2-2' }}</b></span>
          <span>الإجمالي <b dir="ltr">{{ total() | number:'1.2-2' }}</b></span>
          <span>المتبقي على المورد <b dir="ltr" [class.warn]="remaining() > 0">{{ remaining() | number:'1.2-2' }}</b></span>
        </div>

        <div class="sheet-actions">
          <button class="btn primary" [disabled]="busy()" (click)="save()">حفظ الفاتورة وإضافة المخزون</button>
          <button class="btn" (click)="close()">إلغاء</button>
        </div>
      </div>
    </div>
  </div>
  `,
  styles: [`
    .page { display: flex; flex-direction: column; gap: 16px; padding: 22px; }
    .head { display: flex; justify-content: space-between; align-items: flex-end; gap: 16px; flex-wrap: wrap; }
    h1 { font-size: 22px; margin: 0 0 4px; }
    .tbl { width: 100%; border-collapse: collapse; font-size: 13.5px; }
    .tbl th { text-align: right; padding: 10px 12px; color: var(--muted); border-bottom: 1px solid var(--border); }
    .tbl td { padding: 10px 12px; border-bottom: 1px solid rgba(31,45,77,.55); }
    .tbl.compact td, .tbl.compact th { padding: 6px 8px; }
    .mono { font-variant-numeric: tabular-nums; }
    .warn { color: var(--accent); }
    .empty { text-align: center; color: var(--muted); padding: 24px; }
    .modal { position: fixed; inset: 0; background: rgba(4,8,18,.72); display: grid; place-items: center; z-index: 50; padding: 18px; }
    .sheet { width: min(820px, 100%); max-height: 90vh; overflow: auto; background: linear-gradient(180deg, var(--surface), var(--surface-2)); border: 1px solid var(--border); border-radius: var(--radius-lg); padding: 18px; display: flex; flex-direction: column; gap: 12px; }
    .sheet-head { display: flex; justify-content: space-between; align-items: center; }
    .grid2 { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
    label { display: flex; flex-direction: column; gap: 6px; font-size: 13px; color: var(--muted); }
    .addline { display: flex; gap: 8px; }
    .results { display: flex; gap: 6px; flex-wrap: wrap; }
    .chip { background: var(--surface-3); border: 1px solid var(--border); border-radius: 999px; padding: 6px 12px; font-size: 12.5px; color: var(--foreground); }
    .summary { display: flex; gap: 18px; background: var(--surface-3); border-radius: 12px; padding: 10px 14px; font-size: 13px; flex-wrap: wrap; }
    .sheet-actions { display: flex; gap: 8px; }
    @media (max-width: 640px) { .grid2 { grid-template-columns: 1fr; } .page { padding: 14px; } }
  `]
})
export class PurchasesComponent implements OnInit {
  private api = inject(PurchasingApi);
  private pos = inject(PosApi);
  private toast = inject(ToastService);
  protected store = inject(StoreService);

  rows = signal<PurchaseListRow[]>([]);
  suppliers = signal<Supplier[]>([]);
  open = signal(false);
  lines = signal<DraftLine[]>([]);
  found = signal<PosProduct[]>([]);
  busy = signal(false);

  supplierId = '';
  supplierReference = '';
  discount = 0;
  paid = 0;
  notes = '';
  term = '';

  ngOnInit() {
    this.load();
    this.api.suppliers(cleanParams({ page: 1, pageSize: 100 }) as any).subscribe({ next: r => this.suppliers.set(r.items) });
  }

  load() {
    this.api.purchases(cleanParams({ page: 1, pageSize: 50 }) as any).subscribe({
      next: r => this.rows.set(r.items),
      error: () => this.toast.error('تعذر تحميل فواتير الشراء')
    });
  }

  startNew() {
    this.lines.set([]);
    this.found.set([]);
    this.supplierId = '';
    this.supplierReference = '';
    this.discount = 0;
    this.paid = 0;
    this.notes = '';
    this.term = '';
    this.open.set(true);
  }

  close() { this.open.set(false); }

  search() {
    this.pos.products(this.term || undefined, null).subscribe({
      next: p => this.found.set(p.slice(0, 12)),
      error: () => this.found.set([])
    });
  }

  addLine(p: PosProduct) {
    if (this.lines().some(l => l.product.id === p.id)) return;
    this.lines.update(l => [...l, { product: p, quantity: 1, unitCost: p.sellPrice }]);
    this.found.set([]);
    this.term = '';
  }

  setQty(i: number, v: any) { this.lines.update(l => l.map((x, k) => k === i ? { ...x, quantity: +v || 0 } : x)); }
  setCost(i: number, v: any) { this.lines.update(l => l.map((x, k) => k === i ? { ...x, unitCost: +v || 0 } : x)); }
  removeLine(i: number) { this.lines.update(l => l.filter((_, k) => k !== i)); }

  subTotal() { return this.lines().reduce((s, l) => s + l.quantity * l.unitCost, 0); }
  total() { return Math.max(0, this.subTotal() - (this.discount || 0)); }
  remaining() { return Math.max(0, this.total() - (this.paid || 0)); }

  save() {
    if (!this.supplierId) { this.toast.warn('اختر المورد'); return; }
    if (this.lines().length === 0) { this.toast.warn('أضف صنفاً واحداً على الأقل'); return; }

    this.busy.set(true);
    this.api.createPurchase({
      supplierId: this.supplierId,
      supplierReference: this.supplierReference || undefined,
      discountAmount: this.discount || 0,
      paidAmount: this.paid || 0,
      notes: this.notes || undefined,
      items: this.lines().map(l => ({ productId: l.product.id, quantity: l.quantity, unitCost: l.unitCost }))
    }).subscribe({
      next: p => {
        this.busy.set(false);
        this.open.set(false);
        this.toast.success(`تم تسجيل ${p.invoiceNumber} — المخزون اتحدّث`, 'تم');
        this.load();
      },
      error: e => { this.busy.set(false); this.toast.error(e?.error?.error || 'تعذر حفظ الفاتورة'); }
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
