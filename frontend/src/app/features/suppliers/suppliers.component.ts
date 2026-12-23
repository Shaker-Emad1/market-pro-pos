import { Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { PurchasingApi, Supplier } from '../../core/purchasing.api';
import { ToastService } from '../../core/toast.service';
import { StoreService } from '../../core/store.service';

@Component({
  selector: 'mp-suppliers',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
  <div class="page">
    <header class="head">
      <div>
        <h1>الموردون</h1>
        <p class="text-muted">رصيد كل مورد = اللي لسه عليك له من فواتير شراء غير مدفوعة.</p>
      </div>
      <div class="filters">
        <input class="input" placeholder="بحث بالاسم أو التليفون" [(ngModel)]="search" (keyup.enter)="load(1)" />
        <button class="btn" (click)="load(1)">بحث</button>
        <button class="btn primary" (click)="startCreate()">مورد جديد</button>
      </div>
    </header>

    <div class="card">
      <table class="tbl">
        <thead><tr><th>المورد</th><th>التليفون</th><th>عدد الفواتير</th><th>إجمالي المشتريات</th><th>المستحق</th><th></th></tr></thead>
        <tbody>
          <tr *ngFor="let s of rows()">
            <td>{{ s.name }}</td>
            <td dir="ltr">{{ s.phone || '—' }}</td>
            <td dir="ltr">{{ s.purchaseCount }}</td>
            <td dir="ltr">{{ s.totalPurchased | number:'1.2-2' }}</td>
            <td dir="ltr" [class.warn]="s.balance > 0">{{ s.balance | number:'1.2-2' }} {{ store.store().currency }}</td>
            <td class="actions">
              <button class="btn sm" (click)="startPay(s)">سداد</button>
              <button class="btn sm" (click)="startEdit(s)">تعديل</button>
            </td>
          </tr>
          <tr *ngIf="rows().length === 0"><td colspan="6" class="empty">لا يوجد موردون بعد</td></tr>
        </tbody>
      </table>
    </div>

    <div class="modal" *ngIf="form()" (click)="form.set(false)">
      <div class="sheet" (click)="$event.stopPropagation()">
        <h2>{{ editingId() ? 'تعديل مورد' : 'مورد جديد' }}</h2>
        <div class="grid2">
          <label>الاسم <input class="input" [(ngModel)]="draft.name" /></label>
          <label>التليفون <input class="input" dir="ltr" [(ngModel)]="draft.phone" /></label>
          <label>الإيميل <input class="input" dir="ltr" [(ngModel)]="draft.email" /></label>
          <label *ngIf="!editingId()">رصيد افتتاحي <input class="input" type="number" dir="ltr" [(ngModel)]="draft.balance" /></label>
        </div>
        <label class="full">ملاحظات <textarea class="input" rows="2" [(ngModel)]="draft.notes"></textarea></label>
        <div class="sheet-actions">
          <button class="btn primary" (click)="save()">حفظ</button>
          <button class="btn" (click)="form.set(false)">إلغاء</button>
        </div>
      </div>
    </div>

    <div class="modal" *ngIf="paying() as s" (click)="paying.set(null)">
      <div class="sheet" (click)="$event.stopPropagation()">
        <h2>سداد للمورد: {{ s.name }}</h2>
        <p class="text-muted">المستحق الحالي: <span dir="ltr">{{ s.balance | number:'1.2-2' }}</span> {{ store.store().currency }}</p>
        <label>المبلغ <input class="input" type="number" dir="ltr" [(ngModel)]="payAmount" /></label>
        <label>ملاحظة <input class="input" [(ngModel)]="payNotes" /></label>
        <div class="sheet-actions">
          <button class="btn primary" (click)="pay()">تنفيذ السداد</button>
          <button class="btn" (click)="paying.set(null)">إلغاء</button>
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
    .tbl th { text-align: right; padding: 10px 12px; color: var(--muted); border-bottom: 1px solid var(--border); }
    .tbl td { padding: 10px 12px; border-bottom: 1px solid rgba(31,45,77,.55); }
    .warn { color: var(--accent); }
    .actions { display: flex; gap: 6px; }
    .empty { text-align: center; color: var(--muted); padding: 24px; }
    .modal { position: fixed; inset: 0; background: rgba(4,8,18,.72); display: grid; place-items: center; z-index: 50; padding: 18px; }
    .sheet { width: min(560px, 100%); background: linear-gradient(180deg, var(--surface), var(--surface-2)); border: 1px solid var(--border); border-radius: var(--radius-lg); padding: 18px; display: flex; flex-direction: column; gap: 12px; }
    .grid2 { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
    label { display: flex; flex-direction: column; gap: 6px; font-size: 13px; color: var(--muted); }
    .sheet-actions { display: flex; gap: 8px; }
    @media (max-width: 640px) { .grid2 { grid-template-columns: 1fr; } .page { padding: 14px; } }
  `]
})
export class SuppliersComponent implements OnInit {
  private api = inject(PurchasingApi);
  private toast = inject(ToastService);
  protected store = inject(StoreService);

  rows = signal<Supplier[]>([]);
  form = signal<boolean>(false);
  paying = signal<Supplier | null>(null);
  editingId = signal<string | null>(null);
  search = '';
  draft: any = { name: '', phone: '', email: '', notes: '', balance: 0 };
  payAmount = 0;
  payNotes = '';

  ngOnInit() { this.load(1); }

  load(page: number) {
    this.api.suppliers(cleanParams({ search: this.search, page, pageSize: 50 }) as any).subscribe({
      next: r => this.rows.set(r.items),
      error: () => this.toast.error('تعذر تحميل الموردين')
    });
  }

  startCreate() {
    this.editingId.set(null);
    this.draft = { name: '', phone: '', email: '', notes: '', balance: 0 };
    this.form.set(true);
  }

  startEdit(s: Supplier) {
    this.editingId.set(s.id);
    this.draft = { name: s.name, phone: s.phone, email: s.email, notes: s.notes, balance: 0 };
    this.form.set(true);
  }

  save() {
    if (!this.draft.name?.trim()) { this.toast.warn('اسم المورد مطلوب'); return; }
    const id = this.editingId();
    const req = id
      ? this.api.updateSupplier(id, this.draft)
      : this.api.createSupplier(this.draft);

    req.subscribe({
      next: () => { this.form.set(false); this.toast.success('تم الحفظ'); this.load(1); },
      error: e => this.toast.error(e?.error?.error || 'تعذر الحفظ')
    });
  }

  startPay(s: Supplier) {
    this.paying.set(s);
    this.payAmount = s.balance;
    this.payNotes = '';
  }

  pay() {
    const s = this.paying();
    if (!s) return;
    this.api.paySupplier(s.id, this.payAmount, this.payNotes || undefined).subscribe({
      next: () => { this.paying.set(null); this.toast.success('تم تسجيل السداد'); this.load(1); },
      error: e => this.toast.error(e?.error?.error || 'تعذر السداد')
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
