import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, Ui, errorText, poll } from '../core/api';
import { LabelPipe, Status, VnTimePipe } from '../core/format';
import { WorklistItem } from '../core/models';

@Component({
  imports: [FormsModule, Status, LabelPipe, VnTimePipe],
  template: `
    <div class="head"><h1>Cận lâm sàng</h1><select class="auto" aria-label="Trạng thái" [(ngModel)]="status" (ngModelChange)="reload()">
      <option value="">Mọi trạng thái</option><option value="Ordered">Chờ thu tiền</option><option value="Paid">Đã thu tiền</option><option value="Completed">Có kết quả</option></select></div>
    <div class="split">
      <section class="panel"><ul class="list">@for (o of rows(); track o.id) {
        <li><button type="button" [attr.aria-pressed]="o.id === selected()?.id" (click)="select(o)"><span><b>{{ o.patientName }}</b><small>{{ o.serviceName }}</small><small>{{ o.orderedAt | vnTime }}</small></span><app-status [value]="o.status" /></button></li>
      } @empty { <li class="empty">Không có chỉ định nào khớp bộ lọc.</li> }</ul></section>
      @if (selected(); as o) {
        <form class="panel" (ngSubmit)="save(o)">
          <h2>{{ o.serviceName }}</h2><p>{{ o.patientName }} ({{ o.patientCode }}), bệnh án {{ o.encounterCode }}<br /><span class="muted">{{ o.category | label }}, {{ o.orderedBy }} chỉ định</span></p>
          @if (o.status === 'Ordered' && o.requiresPrepayment) { <p class="alert">Người bệnh chưa thanh toán, chưa thể thực hiện.</p> }
          @else if (o.status === 'Completed') { <p class="pre">{{ o.result }}</p> @if (o.conclusion) { <p><b>Kết luận:</b> {{ o.conclusion }}</p> } }
          @else if (o.status !== 'Cancelled') {
            <label>Kết quả<textarea name="result" required [(ngModel)]="result"></textarea></label><br />
            <label>Kết luận<input name="conclusion" [(ngModel)]="conclusion" /></label>
            <div class="actions"><button class="primary" [disabled]="ui.busy() || !result().trim()">Trả kết quả</button></div>
          }
        </form>
      } @else { <p class="panel empty">Chọn một chỉ định để nhập kết quả.</p> }
    </div>`,
  styles: `.auto { width: auto } .pre { white-space: pre-wrap }`,
})
export class Worklist {
  private api = inject(Api);
  protected readonly ui = inject(Ui);
  protected readonly status = signal('Paid');
  protected readonly rows = signal<WorklistItem[]>([]);
  protected readonly selected = signal<WorklistItem | null>(null);
  protected readonly result = signal('');
  protected readonly conclusion = signal('');

  constructor() { poll(() => this.load()); }
  private async load() {
    const status = this.status();
    const rows = await this.api.get<WorklistItem[]>('/emr/service-orders', { status });
    if (status !== this.status()) return;
    this.rows.set(rows);
    const current = rows.find(r => r.id === this.selected()?.id);
    if (current) this.selected.set(current);
  }
  protected reload() { this.selected.set(null); void this.load().catch(e => this.ui.notify(errorText(e), true)); }
  protected select(o: WorklistItem) {
    if (o.id === this.selected()?.id) return;
    this.selected.set(o);
    this.result.set('');
    this.conclusion.set('');
  }
  protected save(o: WorklistItem) {
    void this.ui.run(async () => {
      await this.api.post(`/emr/service-orders/${o.id}/result`, { result: this.result(), conclusion: this.conclusion() });
      this.selected.set(null);
      await this.load();
    }, 'Đã trả kết quả');
  }
}
