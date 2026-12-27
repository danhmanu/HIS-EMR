import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, Ui, errorText, poll } from '../core/api';
import { Status, VnDatePipe, VnTimePipe } from '../core/format';
import { DispenseOrder } from '../core/models';

@Component({
  imports: [FormsModule, Status, VnDatePipe, VnTimePipe],
  template: `
    <div class="head"><h1>Cấp thuốc</h1><select class="auto" aria-label="Trạng thái" [(ngModel)]="status" (ngModelChange)="reload()">
      <option value="">Mọi trạng thái</option><option value="ReadyToDispense">Chờ cấp thuốc</option><option value="AwaitingPayment">Chờ thu tiền</option><option value="OutOfStock">Thiếu thuốc</option><option value="Dispensed">Đã cấp thuốc</option><option value="Cancelled">Đã hủy</option></select></div>
    <div class="split">
      <section class="panel"><ul class="list">@for (o of rows(); track o.id) {
        <li><button type="button" [attr.aria-pressed]="o.id === selectedId()" (click)="selectedId.set(o.id)"><span><b>{{ o.patientName }}</b><small>{{ o.prescriptionCode }}, {{ o.createdAt | vnTime }}</small></span><app-status [value]="o.status" /></button></li>
      } @empty { <li class="empty">Không có đơn thuốc nào khớp bộ lọc.</li> }</ul></section>
      @if (selected(); as o) {
        <section class="panel">
          <div class="head"><div><h2>{{ o.prescriptionCode }}, {{ o.patientName }}</h2><span class="muted">Bệnh án {{ o.encounterCode }}, {{ o.doctorName }} kê</span></div><app-status [value]="o.status" /></div>
          <div class="scroll"><table><thead><tr><th>Thuốc</th><th class="num">Số lượng</th><th>Lấy từ lô</th></tr></thead><tbody>@for (l of o.lines; track l.drugCode) {
            <tr><td><b>{{ l.drugName }}</b><small>{{ l.dosage }}</small></td><td class="num">{{ l.quantity }} {{ l.unit }}</td>
              <td>@for (r of l.reservations; track r.lotNumber) { <div>{{ r.lotNumber }}: {{ r.quantity }} <span class="muted">(hạn {{ r.expiryDate | vnDate }})</span></div> } @empty { <span class="muted">Chưa giữ hàng</span> }</td></tr>
          }</tbody></table></div>
          @if (o.cancelReason) { <p class="muted">Lý do hủy: {{ o.cancelReason }}</p> } @if (o.dispensedAt) { <p class="muted">{{ o.dispensedBy }} cấp lúc {{ o.dispensedAt | vnTime }}</p> }
          @if (o.status !== 'Dispensed' && o.status !== 'Cancelled') {
            <div class="actions"><button type="button" class="danger" [disabled]="ui.busy()" (click)="cancel(o)">Hủy phiếu</button>
              <button type="button" [disabled]="ui.busy()" (click)="act(o, 'allocate', 'Đã giữ hàng')">{{ o.status === 'OutOfStock' ? 'Kiểm tra lại tồn kho' : 'Chọn lại lô' }}</button>
              @if (o.status === 'ReadyToDispense') { <button type="button" class="primary" [disabled]="ui.busy()" (click)="act(o, 'dispense', 'Đã cấp thuốc')">Cấp thuốc</button> }</div>
          }
        </section>
      } @else { <p class="panel empty">Chọn một đơn để cấp thuốc.</p> }
    </div>`,
  styles: `.auto { width: auto }`,
})
export class Dispensing {
  private api = inject(Api);
  protected readonly ui = inject(Ui);
  protected readonly status = signal('ReadyToDispense');
  protected readonly rows = signal<DispenseOrder[]>([]);
  protected readonly selectedId = signal('');
  protected readonly selected = computed(() => this.rows().find(r => r.id === this.selectedId()));

  constructor() { poll(() => this.load()); }
  private async load() {
    const status = this.status();
    const rows = await this.api.get<DispenseOrder[]>('/pha/dispense-orders', { status });
    if (status === this.status()) this.rows.set(rows);
  }
  protected reload() { void this.load().catch(e => this.ui.notify(errorText(e), true)); }
  protected act(o: DispenseOrder, action: string, done: string, body = {}) {
    void this.ui.run(async () => { await this.api.post(`/pha/dispense-orders/${o.id}/${action}`, body); await this.load(); }, done);
  }
  protected async cancel(o: DispenseOrder) {
    const reason = await this.ui.ask({ title: `Hủy phiếu ${o.prescriptionCode}?`, text: 'Thuốc đang giữ được trả về kho. Tiền thuốc đã thu sẽ chuyển sang chờ hoàn.', input: 'Lý do hủy', action: 'Hủy phiếu', danger: true });
    if (reason !== null) this.act(o, 'cancel', 'Đã hủy phiếu', { reason });
  }
}
