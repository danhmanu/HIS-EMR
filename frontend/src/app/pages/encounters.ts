import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Api, Ui, errorText, poll } from '../core/api';
import { PersonPipe, Status, VnTimePipe, today } from '../core/format';
import { Catalogs, EncounterSummary } from '../core/models';
import { Session } from '../core/session';

@Component({
  imports: [FormsModule, RouterLink, Status, PersonPipe, VnTimePipe],
  template: `
    <div class="head"><h1>Danh sách khám</h1>
      <div class="row">
        <input type="search" aria-label="Tìm" placeholder="Họ tên, mã BN, mã BA" [(ngModel)]="search" (ngModelChange)="reload()" />
        <input type="date" aria-label="Ngày" [(ngModel)]="date" (ngModelChange)="reload()" />
        <select aria-label="Phòng khám" [(ngModel)]="department" (ngModelChange)="reload()"><option value="">Mọi phòng khám</option>
          @for (d of departments(); track d.code) { <option [value]="d.code">{{ d.name }}</option> }</select>
        <select aria-label="Trạng thái" [(ngModel)]="status" (ngModelChange)="reload()"><option value="">Mọi trạng thái</option>
          <option value="Registered">Chờ khám</option><option value="InProgress">Đang khám</option><option value="Signed">Đã ký</option><option value="Cancelled">Đã hủy</option></select>
      </div></div>
    <div class="panel scroll">
      <table><thead><tr><th>Người bệnh</th><th>Lý do khám</th><th>Phòng khám</th><th>Đăng ký lúc</th><th>Chẩn đoán chính</th><th>Trạng thái</th><th></th></tr></thead>
        <tbody>@for (e of rows(); track e.id) {
          <tr><td><b>{{ e.patientName }}</b><small>{{ e.patientCode }}, {{ e | person }}</small></td>
            <td>{{ e.reason }} @if (e.isEmergency) { <span class="status bad">Cấp cứu</span> }<small>{{ e.code }}</small></td>
            <td>{{ e.departmentName }}<small>{{ e.doctorName }}</small></td><td>{{ e.registeredAt | vnTime }}</td><td>{{ e.primaryDiagnosis }}</td><td><app-status [value]="e.status" /></td>
            <td class="num">@if (session.can('Doctor', 'Nurse')) { <a [routerLink]="['/kham-benh', e.id]">Mở bệnh án</a> }
              @if (e.status === 'Registered' && session.can('Receptionist')) { <button type="button" class="link danger" (click)="cancel(e)">Hủy khám</button> }</td></tr>
        }</tbody></table>
      @if (!rows().length) { <p class="empty">Không có lượt khám nào khớp bộ lọc.</p> }
    </div>
  `,
})
export class Encounters {
  private api = inject(Api);
  private ui = inject(Ui);
  protected readonly session = inject(Session);
  protected readonly search = signal('');
  protected readonly date = signal(today());
  protected readonly department = signal('');
  protected readonly status = signal('');
  protected readonly rows = signal<EncounterSummary[]>([]);
  protected readonly departments = signal<Catalogs['departments']>([]);

  constructor() {
    void this.api.get<Catalogs>('/emr/catalogs').then(c => this.departments.set(c.departments)).catch(() => {});
    poll(() => this.load());
  }
  private async load() {
    const query = { search: this.search(), date: this.date(), departmentCode: this.department(), status: this.status() };
    const rows = await this.api.get<EncounterSummary[]>('/emr/encounters', query);
    if (query.search === this.search() && query.date === this.date() && query.departmentCode === this.department() && query.status === this.status()) this.rows.set(rows);
  }
  protected reload() {
    void this.load().catch(e => this.ui.notify(errorText(e), true));
  }
  protected async cancel(e: EncounterSummary) {
    if ((await this.ui.ask({ title: 'Hủy lượt khám?', text: `${e.patientName}, ${e.code}. Tiền khám đã thu sẽ chuyển sang chờ hoàn.`, action: 'Hủy khám', danger: true })) === null) return;
    void this.ui.run(async () => { await this.api.post(`/emr/encounters/${e.id}/cancel`); await this.load(); }, 'Đã hủy lượt khám');
  }
}
