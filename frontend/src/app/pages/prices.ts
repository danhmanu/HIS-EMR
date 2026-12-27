import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, Ui } from '../core/api';
import { VndPipe } from '../core/format';
import { Price } from '../core/models';
import { Session } from '../core/session';

@Component({
  imports: [FormsModule, VndPipe],
  template: `
    <div class="head"><h1>Bảng giá dịch vụ</h1><span class="muted">Giá mới chỉ áp dụng cho khoản phát sinh sau khi lưu.</span></div>
    <div class="panel scroll"><table><thead><tr><th>Mã</th><th>Dịch vụ</th><th class="num">Đơn giá</th><th>BHYT</th><th></th></tr></thead><tbody>@for (p of prices(); track p.code) {
      <tr>@if (editing(); as e) { @if (e.code === p.code) {
          <td>{{ p.code }}</td><td>{{ p.name }}</td><td class="num"><input type="number" min="1" aria-label="Đơn giá" [(ngModel)]="e.unitPrice" /></td><td><label class="check"><input type="checkbox" [(ngModel)]="e.insuranceCovered" />Chi trả</label></td>
          <td class="num"><button type="button" class="link" (click)="editing.set(null)">Bỏ qua</button><button type="button" class="primary" [disabled]="ui.busy()" (click)="save(e)">Lưu</button></td> } }
        @if (editing()?.code !== p.code) { <td>{{ p.code }}</td><td>{{ p.name }}</td><td class="num">{{ p.unitPrice | vnd }}</td><td>{{ p.insuranceCovered ? 'Chi trả' : 'Không' }}</td>
          <td class="num">@if (session.can()) { <button type="button" class="link" (click)="editing.set({ code: p.code, name: p.name, unitPrice: p.unitPrice, insuranceCovered: p.insuranceCovered })">Sửa giá</button> }</td> }</tr>
    }</tbody></table></div>`,
})
export class Prices {
  private api = inject(Api);
  protected readonly ui = inject(Ui);
  protected readonly session = inject(Session);
  protected readonly prices = signal<Price[]>([]);
  protected readonly editing = signal<Price | null>(null);

  constructor() { void this.ui.load(() => this.load()); }
  private async load() { this.prices.set(await this.api.get<Price[]>('/pay/prices')); }
  protected save(p: Price) {
    void this.ui.run(async () => { await this.api.put('/pay/prices/' + p.code, { ...p, unitPrice: p.unitPrice ?? 0 }); this.editing.set(null); await this.load(); }, 'Đã lưu giá');
  }
}
