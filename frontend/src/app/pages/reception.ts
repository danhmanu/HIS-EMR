import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, Ui } from '../core/api';
import { PersonPipe, VnDatePipe, today } from '../core/format';
import { Catalogs, Patient } from '../core/models';

const blankPatient = () => ({
  fullName: '', dateOfBirth: '', gender: '', citizenId: '', phone: '', address: '', allergies: '',
  hasCard: false, cardNumber: '', validFrom: '', validTo: '',
});

@Component({
  imports: [FormsModule, PersonPipe, VnDatePipe],
  template: `
    <div class="head"><h1>Tiếp đón</h1><button type="button" class="primary" (click)="edit(null)">Thêm người bệnh mới</button></div>
    <div class="split">
      <section class="panel">
        <label>Tìm người bệnh<input type="search" placeholder="Họ tên, mã BN, CCCD, số thẻ BHYT hoặc điện thoại" [ngModel]="search()" (ngModelChange)="find($event)" /></label>
        <ul class="list">
          @for (p of patients(); track p.id) {
            <li><button type="button" [attr.aria-pressed]="p.id === selected()?.id" (click)="select(p)">
              <span><b>{{ p.fullName }}</b><small>{{ p | person }}, sinh {{ p.dateOfBirth | vnDate }}</small></span><span class="muted">{{ p.code }}</span></button></li>
          } @empty { <li class="empty">Không có người bệnh phù hợp. Thêm mới nếu đây là lần khám đầu.</li> }
        </ul>
      </section>

      @if (editing()) {
        <form class="panel" (ngSubmit)="save()">
          <h2>{{ selected() ? 'Sửa thông tin ' + selected()!.code : 'Người bệnh mới' }}</h2>
          <div class="grid">
            <label class="wide">Họ và tên<input name="fullName" required [(ngModel)]="form().fullName" /></label>
            <label>Ngày sinh<input name="dob" type="date" required min="1900-01-01" [max]="today" [(ngModel)]="form().dateOfBirth" /></label>
            <label>Giới tính<select name="gender" required [(ngModel)]="form().gender"><option value="" disabled>Chọn giới tính</option><option value="Male">Nam</option><option value="Female">Nữ</option><option value="Other">Khác</option></select></label>
            <label>Số CCCD<input name="citizenId" inputmode="numeric" maxlength="12" [(ngModel)]="form().citizenId" /></label>
            <label>Điện thoại<input name="phone" type="tel" [(ngModel)]="form().phone" /></label>
            <label class="wide">Địa chỉ<input name="address" [(ngModel)]="form().address" /></label>
            <label class="wide">Dị ứng (hoạt chất, cách nhau bằng dấu phẩy)<input name="allergies" placeholder="Ví dụ: Penicillin, Ibuprofen" [(ngModel)]="form().allergies" /></label>
            <label class="check wide"><input name="hasCard" type="checkbox" [(ngModel)]="form().hasCard" />Có thẻ BHYT</label>
            @if (form().hasCard) {
              <label class="wide">Số thẻ (15 ký tự)<input name="card" required maxlength="20" [(ngModel)]="form().cardNumber" /></label>
              <label>Có giá trị từ<input name="from" type="date" required [(ngModel)]="form().validFrom" /></label>
              <label>Đến ngày<input name="to" type="date" required [(ngModel)]="form().validTo" /></label>
            }
          </div>
          <div class="actions"><button type="button" (click)="editing.set(false)">Bỏ qua</button><button class="primary" [disabled]="ui.busy()">Lưu người bệnh</button></div>
        </form>
      } @else if (selected(); as p) {
        <div>
          <section class="panel">
            <div class="head"><div><h2>{{ p.fullName }}</h2><span class="muted">{{ p.code }}, {{ p | person }}</span></div><button type="button" (click)="edit(p)">Sửa thông tin</button></div>
            @if (p.allergies.length) { <p class="alert">Dị ứng: {{ p.allergies.join(', ') }}</p> }
            <p>CCCD: {{ p.citizenId || 'chưa có' }}. Điện thoại: {{ p.phone || 'chưa có' }}.<br />Địa chỉ: {{ p.address || 'chưa có' }}</p>
            @if (p.insurance; as i) { <p>Thẻ BHYT {{ i.number }}, hưởng {{ i.coveragePercent }}%, giá trị đến {{ i.validTo | vnDate }}
              @if (i.validTo < today) { <b class="alert">đã hết hạn</b> }</p> }
          </section>
          <form class="panel" (ngSubmit)="register()">
            <h2>Đăng ký khám</h2>
            <div class="grid">
              <label>Phòng khám<select name="dept" required [(ngModel)]="visit().departmentCode">@for (d of catalogs()?.departments; track d.code) { <option [value]="d.code">{{ d.name }}</option> }</select></label>
              <label>Loại khám<select name="exam" required [(ngModel)]="visit().examServiceCode">@for (s of examServices(); track s.code) { <option [value]="s.code">{{ s.name }}</option> }</select></label>
              <label class="wide">Lý do khám<input name="reason" required maxlength="500" [(ngModel)]="visit().reason" /></label>
              <label class="check"><input name="ins" type="checkbox" [disabled]="!p.insurance" [(ngModel)]="visit().useInsurance" />Khám theo BHYT</label>
              <label class="check"><input name="emg" type="checkbox" [(ngModel)]="visit().isEmergency" />Cấp cứu</label>
            </div>
            <div class="actions"><button class="primary" [disabled]="ui.busy()">Đăng ký khám</button></div>
          </form>
        </div>
      } @else { <p class="panel empty">Chọn một người bệnh để đăng ký khám.</p> }
    </div>
  `,
})
export class Reception {
  private api = inject(Api);
  protected readonly ui = inject(Ui);
  protected readonly today = today();
  protected readonly search = signal('');
  protected readonly patients = signal<Patient[]>([]);
  protected readonly selected = signal<Patient | null>(null);
  protected readonly editing = signal(false);
  protected readonly form = signal(blankPatient());
  protected readonly visit = signal(this.blankVisit(false));
  protected readonly catalogs = signal<Catalogs | null>(null);
  protected readonly examServices = () => this.catalogs()?.services.filter(s => s.category === 'Exam') ?? [];
  private timer?: ReturnType<typeof setTimeout>;

  constructor() {
    void this.ui.load(async () => {
      this.catalogs.set(await this.api.get<Catalogs>('/emr/catalogs'));
      await this.load();
    });
  }

  protected find(text: string) {
    this.search.set(text);
    clearTimeout(this.timer);
    this.timer = setTimeout(() => void this.load().catch(() => this.ui.notify('Không tìm được người bệnh. Thử lại.', true)), 250);
  }
  private async load() {
    const text = this.search();
    const found = await this.api.get<Patient[]>('/emr/patients', { search: text });
    if (text === this.search()) this.patients.set(found);
  }
  protected select(p: Patient) {
    this.selected.set(p);
    this.editing.set(false);
    this.visit.set(this.blankVisit(!!p.insurance && p.insurance.validTo >= this.today));
  }
  private blankVisit(useInsurance: boolean) {
    return { departmentCode: 'NOI', examServiceCode: 'KB01', reason: '', isEmergency: false, useInsurance };
  }
  protected edit(p: Patient | null) {
    this.selected.set(p);
    this.form.set(!p ? blankPatient() : {
      fullName: p.fullName, dateOfBirth: p.dateOfBirth, gender: p.gender, citizenId: p.citizenId ?? '', phone: p.phone ?? '', address: p.address ?? '',
      allergies: p.allergies.join(', '), hasCard: !!p.insurance, cardNumber: p.insurance?.number ?? '', validFrom: p.insurance?.validFrom ?? '', validTo: p.insurance?.validTo ?? '',
    });
    this.editing.set(true);
  }
  protected save() {
    const f = this.form();
    if (!f.gender) return this.ui.notify('Chọn giới tính của người bệnh.', true);
    if (!f.dateOfBirth || (f.hasCard && (!f.validFrom || !f.validTo))) return this.ui.notify('Nhập đủ ngày sinh và hạn thẻ BHYT.', true);
    const body = {
      fullName: f.fullName, dateOfBirth: f.dateOfBirth, gender: f.gender, citizenId: f.citizenId, phone: f.phone, address: f.address, allergies: f.allergies.split(','),
      insurance: f.hasCard ? { number: f.cardNumber, validFrom: f.validFrom, validTo: f.validTo } : null,
    };
    void this.ui.run(async () => {
      const p = this.selected();
      const { id } = p ? await this.api.put<{ id: string }>('/emr/patients/' + p.id, body) : await this.api.post<{ id: string }>('/emr/patients', body);
      this.select(await this.api.get<Patient>('/emr/patients/' + id));
      await this.load();
    }, 'Đã lưu người bệnh');
  }
  protected register() {
    void this.ui.run(async () => {
      await this.api.post('/emr/encounters', { patientId: this.selected()!.id, ...this.visit() });
      this.selected.set(null);
    }, 'Đã đăng ký khám');
  }
}
