import { Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ShiftsApi, Shift } from '../../core/shifts.api';
import { ToastService } from '../../core/toast.service';
import { StoreService } from '../../core/store.service';

@Component({
  selector: 'mp-shifts',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
  <div class="page">
    <header class="head">
      <div>
        <h1>الورديات والخزنة</h1>
        <p class="text-muted">المتوقع = مبلغ الفتح + مبيعات نقدية − مرتجعات نقدية − مصاريف نقدية.</p>
      </div>
    </header>

    <div class="card current" *ngIf="current() as s; else noShift">
      <div class="row-top">
        <div>
          <span class="badge">وردية مفتوحة</span>
          <p class="text-muted">بدأت {{ s.openedAt | date:'dd/MM/yyyy HH:mm' }}</p>
        </div>
        <div class="nums">
          <div><span class="text-muted">الفتح</span><b dir="ltr">{{ s.openingCash | number:'1.2-2' }}</b></div>
          <div><span class="text-muted">مبيعات نقدية</span><b dir="ltr">{{ s.cashSales | number:'1.2-2' }}</b></div>
          <div><span class="text-muted">مرتجعات</span><b dir="ltr">{{ s.cashRefunds | number:'1.2-2' }}</b></div>
          <div><span class="text-muted">مصاريف</span><b dir="ltr">{{ s.cashExpenses | number:'1.2-2' }}</b></div>
          <div class="hl"><span>المتوقع في الدرج</span><b dir="ltr">{{ s.expectedCash | number:'1.2-2' }}</b></div>
        </div>
      </div>

      <div class="cols">
        <div class="box">
          <h3>مصروف نقدي</h3>
          <div class="inline">
            <input class="input" type="number" min="0" dir="ltr" placeholder="المبلغ" [(ngModel)]="expAmount" />
            <input class="input" placeholder="السبب" [(ngModel)]="expReason" />
            <button class="btn" (click)="addExpense()">إضافة</button>
          </div>
          <ul class="exps">
            <li *ngFor="let e of s.expenses">
              <span dir="ltr">{{ e.amount | number:'1.2-2' }}</span>
              <span>{{ e.reason }}</span>
              <span class="text-muted">{{ e.createdAt | date:'HH:mm' }}</span>
            </li>
            <li *ngIf="!s.expenses.length" class="text-muted">لا مصاريف مسجلة</li>
          </ul>
        </div>

        <div class="box">
          <h3>إغلاق الوردية</h3>
          <div class="inline">
            <input class="input" type="number" min="0" dir="ltr" placeholder="المبلغ المعدود في الدرج" [(ngModel)]="counted" />
            <button class="btn danger" (click)="closeShift()">إغلاق وحساب الفرق</button>
          </div>
          <p class="text-muted">لو المعدود أقل أو أكبر من المتوقع، الفرق بيتسجل تلقائياً.</p>
        </div>
      </div>
    </div>

    <ng-template #noShift>
      <div class="card open">
        <h3>مفيش وردية مفتوحة</h3>
        <p class="text-muted">ابدأ وردية بمبلغ الفكة اللي في الدرج.</p>
        <div class="inline">
          <input class="input" type="number" min="0" dir="ltr" placeholder="مبلغ الفتح" [(ngModel)]="opening" />
          <button class="btn primary" (click)="openShift()">فتح وردية</button>
        </div>
      </div>
    </ng-template>

    <div class="card">
      <h3>سجل الورديات</h3>
      <table class="tbl">
        <thead><tr><th>الفتح</th><th>الإغلاق</th><th>الفتح</th><th>المتوقع</th><th>المعدود</th><th>الفرق</th><th>فواتير</th><th>مبيعات</th></tr></thead>
        <tbody>
          <tr *ngFor="let s of history()">
            <td>{{ s.openedAt | date:'dd/MM HH:mm' }}</td>
            <td>{{ s.closedAt ? (s.closedAt | date:'dd/MM HH:mm') : '—' }}</td>
            <td dir="ltr">{{ s.openingCash | number:'1.2-2' }}</td>
            <td dir="ltr">{{ s.expectedCash | number:'1.2-2' }}</td>
            <td dir="ltr">{{ s.countedCash | number:'1.2-2' }}</td>
            <td dir="ltr" [class.neg]="s.variance < 0" [class.pos]="s.variance > 0">
              {{ s.status === 'Closed' ? (s.variance | number:'1.2-2') : '—' }}
            </td>
            <td dir="ltr">{{ s.invoiceCount }}</td>
            <td dir="ltr">{{ s.totalSales | number:'1.2-2' }}</td>
          </tr>
          <tr *ngIf="history().length === 0"><td colspan="8" class="empty">لا يوجد سجل بعد</td></tr>
        </tbody>
      </table>
    </div>
  </div>
  `,
  styles: [`
    .page { display: flex; flex-direction: column; gap: 16px; padding: 22px; }
    h1 { font-size: 22px; margin: 0 0 4px; }
    h3 { margin: 0 0 8px; font-size: 15px; }
    .card { padding: 16px; }
    .row-top { display: flex; justify-content: space-between; gap: 16px; flex-wrap: wrap; }
    .nums { display: grid; grid-template-columns: repeat(5, minmax(90px, 1fr)); gap: 10px; }
    .nums > div { background: var(--surface-3); border-radius: 12px; padding: 8px 10px; display: flex; flex-direction: column; gap: 4px; font-size: 12.5px; }
    .nums .hl { background: rgba(14,165,164,.16); border: 1px solid rgba(14,165,164,.35); }
    .cols { display: grid; grid-template-columns: 1fr 1fr; gap: 14px; margin-top: 16px; }
    .box { background: var(--surface-3); border-radius: 14px; padding: 12px; }
    .inline { display: flex; gap: 8px; flex-wrap: wrap; }
    .inline .input { flex: 1; min-width: 120px; }
    .exps { list-style: none; padding: 0; margin: 10px 0 0; display: flex; flex-direction: column; gap: 6px; font-size: 13px; }
    .exps li { display: flex; gap: 10px; justify-content: space-between; }
    .tbl { width: 100%; border-collapse: collapse; font-size: 13.5px; }
    .tbl th { text-align: right; padding: 10px 12px; color: var(--muted); border-bottom: 1px solid var(--border); }
    .tbl td { padding: 10px 12px; border-bottom: 1px solid rgba(31,45,77,.55); }
    .neg { color: var(--danger); }
    .pos { color: var(--success); }
    .empty { text-align: center; color: var(--muted); padding: 20px; }
    @media (max-width: 800px) { .cols { grid-template-columns: 1fr; } .nums { grid-template-columns: repeat(2, 1fr); } .page { padding: 14px; } }
  `]
})
export class ShiftsComponent implements OnInit {
  private api = inject(ShiftsApi);
  private toast = inject(ToastService);
  protected store = inject(StoreService);

  current = signal<Shift | null>(null);
  history = signal<Shift[]>([]);
  opening = 0;
  counted = 0;
  expAmount = 0;
  expReason = '';

  ngOnInit() { this.refresh(); }

  refresh() {
    this.api.current().subscribe({ next: s => this.current.set(s), error: () => this.current.set(null) });
    this.api.history(1, 20).subscribe({ next: r => this.history.set(r.items), error: () => {} });
  }

  openShift() {
    this.api.open(this.opening || 0).subscribe({
      next: () => { this.toast.success('تم فتح الوردية'); this.refresh(); },
      error: e => this.toast.error(e?.error?.error || 'تعذر فتح الوردية')
    });
  }

  addExpense() {
    const s = this.current();
    if (!s) return;
    this.api.addExpense(s.id, this.expAmount, this.expReason).subscribe({
      next: () => { this.expAmount = 0; this.expReason = ''; this.toast.success('تم تسجيل المصروف'); this.refresh(); },
      error: e => this.toast.error(e?.error?.error || 'تعذر تسجيل المصروف')
    });
  }

  closeShift() {
    const s = this.current();
    if (!s) return;
    this.api.close(s.id, this.counted || 0).subscribe({
      next: r => {
        this.toast.success(`تم إغلاق الوردية — الفرق ${r.variance}`, 'تم');
        this.counted = 0;
        this.refresh();
      },
      error: e => this.toast.error(e?.error?.error || 'تعذر إغلاق الوردية')
    });
  }
}
