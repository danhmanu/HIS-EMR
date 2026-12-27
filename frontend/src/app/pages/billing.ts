import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, Ui, errorText, poll } from '../core/api';
import { LabelPipe, Status, VnTimePipe, VndPipe, today } from '../core/format';
import { Account, AccountSummary, DailyReport } from '../core/models';

@Component({
  imports: [FormsModule, Status, VndPipe, VnTimePipe, LabelPipe],
  template: `
    <div class="head"><h1>Viện phí</h1>@if (report(); as r) { <p class="muted today">Hôm nay: {{ r.paymentCount }} biên lai, thu <b>{{ r.collected | vnd }}</b>, hoàn <b>{{ r.refunded | vnd }}</b></p> }</div>
    <div class="split">
      <section class="panel"><div class="row filter"><input type="search" aria-label="Tìm hồ sơ" placeholder="Họ tên, mã BN, mã BA" [(ngModel)]="search" (ngModelChange)="reload()" />
          <label class="check"><input type="checkbox" [(ngModel)]="onlyDue" (ngModelChange)="reload()" />Cần thu hoặc hoàn</label></div>
        <ul class="list">@for (a of rows(); track a.id) {
          <li><button type="button" [attr.aria-pressed]="a.id === account()?.id" (click)="open(a.id)"><span><b>{{ a.patientName }}</b><small>{{ a.encounterCode }}, {{ a.openedAt | vnTime }}</small></span>
            <span class="num">@if (a.hasPending) { <b>{{ a.amountDue | vnd }}</b> }@if (a.refundDue) { <small class="refund">Hoàn {{ a.refundDue | vnd }}</small> }@if (!a.hasPending && !a.refundDue) { <small>Đã xong</small> }</span></button></li>
        } @empty { <li class="empty">Không có hồ sơ nào khớp bộ lọc.</li> }</ul></section>
      @if (account(); as a) {
        <section class="panel">
          <h2>{{ a.patientName }}</h2><p class="muted">{{ a.patientCode }}, bệnh án {{ a.encounterCode }}. {{ a.insuranceNumber ? 'Thẻ BHYT ' + a.insuranceNumber + ', hưởng ' + a.coveragePercent + '%' : 'Không dùng BHYT' }}</p>
          <div class="scroll"><table><thead><tr><th>Khoản</th><th class="num">Thành tiền</th><th class="num">BHYT trả</th><th class="num">Người bệnh trả</th><th></th></tr></thead><tbody>@for (l of a.lines; track l.id) {
            <tr [class.off]="l.status === 'Voided' || l.status === 'Refunded'"><td>{{ l.name }}<small>{{ l.type | label }}, {{ l.quantity }} × {{ l.unitPrice | vnd }}</small></td><td class="num">{{ l.amount | vnd }}</td><td class="num">{{ l.insuranceAmount | vnd }}</td><td class="num"><b>{{ l.patientAmount | vnd }}</b></td><td><app-status [value]="l.status" /></td></tr>
          }</tbody></table></div>
          @if (pending() || refunds()) {
            <div class="pay"><label>Hình thức<select [(ngModel)]="method"><option value="Cash">Tiền mặt</option><option value="Card">Thẻ</option><option value="Transfer">Chuyển khoản</option></select></label>
              @if (refunds()) { <button type="button" class="danger" [disabled]="ui.busy()" (click)="settle(a, 'refunds', refund())">Hoàn {{ refund() | vnd }}</button> }
              @if (pending()) { <button type="button" class="primary" [disabled]="ui.busy()" (click)="settle(a, 'payments', due())">Thu {{ due() | vnd }}</button> }</div>
          }
          @if (a.payments.length) { <h2 class="gap">Biên lai</h2><div class="scroll"><table><tbody>@for (p of a.payments; track p.id) {
            <tr><td><b>{{ p.code }}</b><small>{{ p.createdAt | vnTime }}, {{ p.cashierName }}</small></td><td>{{ p.kind | label }}, {{ p.method | label }}</td><td class="num">{{ p.amount | vnd }}</td></tr> }</tbody></table></div> }
        </section>
      } @else { <p class="panel empty">Chọn một hồ sơ để thu tiền.</p> }
    </div>`,
  styles: `.today { margin: 0 } .filter { margin-bottom: 8px } .filter input[type=search] { flex: 1; min-width: 180px } .refund { color: var(--bad) !important } .off td { color: var(--muted); text-decoration: line-through } .off td:last-child { text-decoration: none }
    .pay { display: flex; justify-content: flex-end; align-items: end; gap: 12px; flex-wrap: wrap; border-top: 1px solid var(--line); padding-top: 14px } .pay button { font-size: 17px; padding: 8px 20px } .gap { margin-top: 20px }`,
})
export class Billing {
  private api = inject(Api);
  protected readonly ui = inject(Ui);
  protected readonly search = signal('');
  protected readonly onlyDue = signal(true);
  protected readonly method = signal('Cash');
  protected readonly rows = signal<AccountSummary[]>([]);
  protected readonly account = signal<Account | null>(null);
  protected readonly report = signal<DailyReport | null>(null);
  private lines = (status: string) => this.account()?.lines.filter(l => l.status === status) ?? [];
  protected readonly pending = computed(() => this.lines('Pending').length);
  protected readonly refunds = computed(() => this.lines('RefundDue').length);
  protected readonly due = computed(() => this.lines('Pending').reduce((s, l) => s + l.patientAmount, 0));
  protected readonly refund = computed(() => this.lines('RefundDue').reduce((s, l) => s + l.patientAmount, 0));

  constructor() { poll(() => this.load()); }
  private async load() {
    const [search, onlyDue, current] = [this.search(), this.onlyDue(), this.account()?.id];
    const [rows, report, account] = await Promise.all([
      this.api.get<AccountSummary[]>('/pay/accounts', { search, onlyDue }), this.api.get<DailyReport>('/pay/reports/daily', { date: today() }),
      current ? this.api.get<Account>('/pay/accounts/' + current) : null,
    ]);
    if (search === this.search() && onlyDue === this.onlyDue()) this.rows.set(rows);
    this.report.set(report);
    if (account && current === this.account()?.id) this.account.set(account);
  }
  protected reload() { void this.load().catch(e => this.ui.notify(errorText(e), true)); }
  protected open(id: string) { void this.ui.run(async () => this.account.set(await this.api.get<Account>('/pay/accounts/' + id))); }
  protected async settle(a: Account, kind: 'payments' | 'refunds', amount: number) {
    const pay = kind === 'payments';
    const money = new VndPipe().transform(amount);
    if ((await this.ui.ask({ title: `${pay ? 'Thu' : 'Hoàn'} ${money}?`, text: `${a.patientName}, ${a.encounterCode}.`, action: pay ? 'Đã nhận đủ tiền' : 'Đã trả tiền', danger: !pay })) === null) return;
    void this.ui.run(async () => { await this.api.post(`/pay/accounts/${a.id}/${kind}`, { method: this.method(), expectedAmount: amount }); }, pay ? 'Đã thu tiền' : 'Đã hoàn tiền').then(() => this.reload());
  }
}
