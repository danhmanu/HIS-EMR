import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, Ui, errorText } from '../core/api';
import { LabelPipe, VnDatePipe, VnTimePipe, VndPipe } from '../core/format';
import { Drug, StockMovement } from '../core/models';

const blankDrug = () => ({ code: '', name: '', activeIngredient: '', unit: 'Viên', unitPrice: null as number | null, insuranceCovered: true, minStock: 0, isActive: true });
const blankReceipt = () => ({ lotNumber: '', expiryDate: '', quantity: null as number | null, reference: '' });

@Component({
  imports: [FormsModule, VndPipe, VnDatePipe, VnTimePipe, LabelPipe],
  template: `
    <div class="head"><h1>Kho dược</h1><div class="row"><input type="search" aria-label="Tìm thuốc" placeholder="Tên, mã hoặc hoạt chất" [(ngModel)]="search" (ngModelChange)="reload()" />
      <label class="check"><input type="checkbox" [(ngModel)]="onlyLow" />Chỉ thuốc sắp hết</label><button type="button" class="primary" (click)="edit(null)">Thêm thuốc</button></div></div>
    <div class="split">
      <section class="panel"><ul class="list">@for (d of visible(); track d.id) {
        <li><button type="button" [attr.aria-pressed]="d.id === selectedId()" (click)="select(d.id)"><span><b>{{ d.name }}</b><small>{{ d.code }}, {{ d.unitPrice | vnd }}/{{ d.unit }}</small></span>
          <span class="num">{{ d.available }}<small>@if (!d.isActive) { Ngừng dùng } @else if (d.available <= d.minStock) { <span class="low">Sắp hết</span> } @else { có thể xuất }</small></span></button></li>
      } @empty { <li class="empty">Không có thuốc phù hợp.</li> }</ul></section>
      @if (form(); as f) {
        <form class="panel" (ngSubmit)="save()"><h2>{{ selected() ? 'Sửa ' + selected()!.code : 'Thêm thuốc' }}</h2><div class="grid">
          @if (!selected()) { <label>Mã thuốc<input name="code" required maxlength="30" [(ngModel)]="f.code" /></label> }
          <label class="wide">Tên thuốc<input name="name" required [(ngModel)]="f.name" /></label><label class="wide">Hoạt chất<input name="ingredient" required [(ngModel)]="f.activeIngredient" /></label>
          <label>Đơn vị<input name="unit" required [(ngModel)]="f.unit" /></label><label>Đơn giá (đồng)<input name="price" type="number" min="1" required [(ngModel)]="f.unitPrice" /></label>
          <label>Tồn tối thiểu<input name="min" type="number" min="0" required [(ngModel)]="f.minStock" /></label>
          <label class="check"><input name="covered" type="checkbox" [(ngModel)]="f.insuranceCovered" />BHYT chi trả</label><label class="check"><input name="active" type="checkbox" [(ngModel)]="f.isActive" />Đang sử dụng</label></div>
          <div class="actions"><button type="button" (click)="form.set(null)">Bỏ qua</button><button class="primary" [disabled]="ui.busy()">Lưu thuốc</button></div></form>
      } @else if (selected(); as d) {
        <div>
          <section class="panel"><div class="head"><div><h2>{{ d.name }}</h2><span class="muted">{{ d.activeIngredient }}. {{ d.insuranceCovered ? 'BHYT chi trả' : 'Ngoài danh mục BHYT' }}</span></div><button type="button" (click)="edit(d)">Sửa thuốc</button></div>
            <div class="scroll"><table><thead><tr><th>Số lô</th><th>Hạn dùng</th><th class="num">Tồn</th><th class="num">Đang giữ</th></tr></thead><tbody>@for (b of d.batches; track b.lotNumber) { <tr><td>{{ b.lotNumber }}</td><td>{{ b.expiryDate | vnDate }}</td><td class="num">{{ b.onHand }}</td><td class="num">{{ b.reserved }}</td></tr> }</tbody></table></div>
            @if (!d.batches.length) { <p class="empty">Chưa có tồn kho.</p> }</section>
          <form class="panel" (ngSubmit)="receive(d)"><h2>Nhập kho</h2><div class="grid"><label>Số lô<input name="lot" required [(ngModel)]="receipt().lotNumber" /></label><label>Hạn dùng<input name="exp" type="date" required [(ngModel)]="receipt().expiryDate" /></label>
            <label>Số lượng ({{ d.unit }})<input name="qty" type="number" min="1" required [(ngModel)]="receipt().quantity" /></label><label>Số chứng từ<input name="ref" [(ngModel)]="receipt().reference" /></label></div>
            <div class="actions"><button class="primary" [disabled]="ui.busy()">Nhập kho</button></div></form>
          <section class="panel"><h2>Thẻ kho</h2><div class="scroll"><table><thead><tr><th>Thời gian</th><th>Loại</th><th>Lô</th><th class="num">Số lượng</th><th class="num">Tồn lô</th><th>Chứng từ</th></tr></thead><tbody>
            @for (m of movements(); track $index) { <tr><td>{{ m.at | vnTime }}</td><td>{{ m.type | label }}</td><td>{{ m.lotNumber }}</td><td class="num">{{ m.quantity }}</td><td class="num">{{ m.balanceAfter }}</td><td>{{ m.reference }}<small>{{ m.userName }}</small></td></tr> }</tbody></table></div></section>
        </div>
      } @else { <p class="panel empty">Chọn một thuốc để xem lô và nhập kho.</p> }
    </div>`,
  styles: `.low { color: var(--bad); font-weight: 600 }`,
})
export class Stock {
  private api = inject(Api);
  protected readonly ui = inject(Ui);
  protected readonly search = signal('');
  protected readonly onlyLow = signal(false);
  protected readonly drugs = signal<Drug[]>([]);
  protected readonly visible = computed(() => (this.onlyLow() ? this.drugs().filter(d => d.isActive && d.available <= d.minStock) : this.drugs()));
  protected readonly selectedId = signal('');
  protected readonly selected = computed(() => this.drugs().find(d => d.id === this.selectedId()));
  protected readonly movements = signal<StockMovement[]>([]);
  protected readonly form = signal<ReturnType<typeof blankDrug> | null>(null);
  protected readonly receipt = signal(blankReceipt());

  constructor() { this.reload(); }
  protected reload() { void this.load().catch(e => this.ui.notify(errorText(e), true)); }
  private async load() {
    const search = this.search();
    const drugs = await this.api.get<Drug[]>('/pha/drugs', { search });
    if (search === this.search()) this.drugs.set(drugs);
  }
  private async loadMovements(id: string) {
    const list = await this.api.get<StockMovement[]>(`/pha/drugs/${id}/movements`);
    if (id === this.selectedId()) this.movements.set(list);
  }
  protected select(id: string) {
    this.selectedId.set(id);
    this.form.set(null);
    this.receipt.set(blankReceipt());
    this.movements.set([]);
    void this.loadMovements(id).catch(e => this.ui.notify(errorText(e), true));
  }
  protected edit(d: Drug | null) {
    this.selectedId.set(d?.id ?? '');
    this.form.set(d ? { code: d.code, name: d.name, activeIngredient: d.activeIngredient, unit: d.unit, unitPrice: d.unitPrice, insuranceCovered: d.insuranceCovered, minStock: d.minStock, isActive: d.isActive } : blankDrug());
  }
  protected save() {
    const body = { ...this.form()!, unitPrice: this.form()!.unitPrice ?? 0, minStock: this.form()!.minStock ?? 0 };
    void this.ui.run(async () => {
      const id = this.selectedId();
      const saved = id ? await this.api.put<{ id: string }>('/pha/drugs/' + id, body) : await this.api.post<{ id: string }>('/pha/drugs', body);
      await this.load();
      this.select(saved.id);
    }, 'Đã lưu thuốc');
  }
  protected receive(d: Drug) {
    if (!this.receipt().expiryDate) return this.ui.notify('Nhập hạn dùng của lô thuốc.', true);
    void this.ui.run(async () => {
      await this.api.post(`/pha/drugs/${d.id}/receipts`, { ...this.receipt(), quantity: this.receipt().quantity ?? 0 });
      this.receipt.set(blankReceipt());
      await Promise.all([this.load(), this.loadMovements(d.id)]);
    }, 'Đã nhập kho');
  }
}
