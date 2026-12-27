import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Api, Ui } from '../core/api';
import { LabelPipe, PersonPipe, Status, VnDatePipe, VnTimePipe } from '../core/format';
import { Catalogs, Diagnosis, DrugRef, EncounterDetail, EncounterSummary, Icd, ServiceOrder, Vitals } from '../core/models';
import { Picker } from '../core/picker';
import { Session } from '../core/session';

interface RxLine { drug: DrugRef; quantity: number | null; dosage: string }

const noVitals = (): Vitals => ({ temperature: null, pulse: null, systolic: null, diastolic: null, respiratoryRate: null, spO2: null, heightCm: null, weightKg: null });
const VITALS: { key: keyof Vitals; name: string; step?: number }[] = [
  { key: 'temperature', name: 'Nhiệt độ (°C)', step: 0.1 }, { key: 'pulse', name: 'Mạch (lần/phút)' }, { key: 'systolic', name: 'HA tâm thu (mmHg)' }, { key: 'diastolic', name: 'HA tâm trương (mmHg)' },
  { key: 'respiratoryRate', name: 'Nhịp thở (lần/phút)' }, { key: 'spO2', name: 'SpO2 (%)' }, { key: 'heightCm', name: 'Chiều cao (cm)', step: 0.1 }, { key: 'weightKg', name: 'Cân nặng (kg)', step: 0.1 },
];

@Component({
  imports: [FormsModule, RouterLink, Picker, Status, PersonPipe, VnDatePipe, VnTimePipe, LabelPipe],
  template: `
    @if (record(); as r) {
      <header class="patient">
        <div><h1>{{ r.patient.fullName }}</h1>
          <span>{{ r.patient.code }}, {{ r.patient | person }}, sinh {{ r.patient.dateOfBirth | vnDate }}. {{ r.insuranceNumber ? 'BHYT ' + r.coveragePercent + '%' : 'Không dùng BHYT' }}</span></div>
        @if (r.patient.allergies.length) { <strong class="alert">Dị ứng: {{ r.patient.allergies.join(', ') }}</strong> }
        <div class="row right">@if (r.isEmergency) { <span class="status bad">Cấp cứu</span> }<app-status [value]="r.status" /><button type="button" [disabled]="ui.busy()" (click)="refresh()">Tải lại</button></div>
      </header>
      <p class="muted">{{ r.code }}, {{ r.departmentName }}, đăng ký {{ r.registeredAt | vnTime }}. Lý do khám: <b>{{ r.reason }}</b>@if (r.doctorName) {. Bác sĩ: {{ r.doctorName }}}</p>

      @if (r.status === 'Registered' && doctor()) { <section class="panel row"><span>Người bệnh đang chờ khám.</span><button type="button" class="primary" [disabled]="ui.busy()" (click)="start()">Bắt đầu khám</button></section> }
      @if (r.signedAt) {
        <section class="panel">
          @if (r.signatureValid) { <b>Bệnh án do {{ r.signedBy }} ký lúc {{ r.signedAt | vnTime }}. Nội dung còn nguyên vẹn.</b> }
          @else { <p class="alert" role="alert">Nội dung bệnh án không khớp với lúc ký. Báo quản trị hệ thống kiểm tra.</p> }
          <small class="muted hash">SHA-256: {{ r.contentHash }}</small>
        </section>
      }

      <div class="split">
        <div>
          <form class="panel" (ngSubmit)="saveVitals()">
            <h2>Sinh hiệu @if (r.vitals?.bmi) { <small class="muted">BMI {{ r.vitals!.bmi }}</small> }</h2>
            <fieldset [disabled]="!open()"><div class="grid tight">
              @for (v of vitalFields; track v.key) { <label>{{ v.name }}<input type="number" [name]="v.key" [step]="v.step ?? 1" [disabled]="!open()" [(ngModel)]="$any(vitals())[v.key]" /></label> }
            </div></fieldset>
            @if (open()) { <div class="actions"><button [disabled]="ui.busy()">Lưu sinh hiệu</button></div> }
          </form>

          <section class="panel">
            <h2>Lịch sử khám</h2>
            <ul class="history">@for (h of history(); track h.id) {
              <li><a [routerLink]="['/kham-benh', h.id]">{{ h.registeredAt | vnTime }}</a> {{ h.primaryDiagnosis || h.reason }}<small class="muted">{{ h.departmentName }}</small></li>
            } @empty { <li class="muted">Chưa có lượt khám nào trước đây.</li> }</ul>
          </section>
        </div>

        <div>
          <form class="panel" (ngSubmit)="saveExam()">
            <h2>Khám bệnh và chẩn đoán</h2>
            <div class="stack">
              <label>Bệnh sử<textarea name="history" [disabled]="!writable()" [(ngModel)]="exam().history" (ngModelChange)="dirty.set(true)"></textarea></label>
              <label>Khám lâm sàng<textarea name="physical" [disabled]="!writable()" [(ngModel)]="exam().physicalExam" (ngModelChange)="dirty.set(true)"></textarea></label>
              <div><b class="sub">Chẩn đoán (ICD-10)</b>
                @if (writable()) { <app-picker path="/emr/icd10" label="Tìm mã hoặc tên bệnh" (picked)="addDiagnosis($event)" /> }
                <ul class="diagnoses">@for (d of diagnoses(); track d.icdCode) {
                  <li><label class="check"><input type="radio" name="primary" [disabled]="!writable()" [checked]="d.isPrimary" (change)="setPrimary(d.icdCode)" /><b>{{ d.icdCode }}</b> {{ d.name }}</label>
                    <span class="muted">{{ d.isPrimary ? 'Bệnh chính' : 'Bệnh kèm theo' }}</span>
                    @if (writable()) { <button type="button" class="link danger" [attr.aria-label]="'Bỏ ' + d.name" (click)="removeDiagnosis(d.icdCode)">Bỏ</button> }</li>
                } @empty { <li class="muted">Chưa có chẩn đoán.</li> }</ul></div>
              <label>Hướng điều trị<textarea name="plan" [disabled]="!writable()" [(ngModel)]="exam().treatmentPlan" (ngModelChange)="dirty.set(true)"></textarea></label>
            </div>
            @if (writable()) { <div class="actions">@if (dirty()) { <span class="muted">Có thay đổi chưa lưu</span> }<button class="primary" [disabled]="ui.busy() || !dirty()">Lưu khám bệnh</button></div> }
          </form>

          <section class="panel">
            <h2>Chỉ định cận lâm sàng</h2>
            @if (r.orders.length) { <div class="scroll"><table><tbody>@for (o of r.orders; track o.id) {
              <tr><td><b>{{ o.serviceName }}</b><small>{{ o.category | label }}, {{ o.orderedAt | vnTime }}</small>
                  @if (o.result) { <p class="result">{{ o.result }}@if (o.conclusion) {<br /><b>Kết luận: {{ o.conclusion }}</b>}</p> }</td>
                <td class="num"><app-status [value]="o.status" />@if (writable() && (o.status === 'Ordered' || o.status === 'Paid')) { <button type="button" class="link danger" (click)="cancelOrder(o)">Hủy</button> }</td></tr>
            }</tbody></table></div> } @else { <p class="muted">Chưa có chỉ định.</p> }
            @if (writable()) {
              <details><summary>Thêm chỉ định</summary><div class="services">
                @for (s of services(); track s.code) { <label class="check"><input type="checkbox" [checked]="chosen().has(s.code)" (change)="toggle(s.code)" />{{ s.name }}</label> }</div>
                <div class="actions"><button type="button" class="primary" [disabled]="ui.busy() || !chosen().size" (click)="orderServices()">Gửi {{ chosen().size || '' }} chỉ định</button></div></details>
            }
          </section>

          <section class="panel">
            <h2>Đơn thuốc</h2>
            @for (p of r.prescriptions; track p.id) {
              <div class="rx"><div class="row between"><b>{{ p.code }}</b><app-status [value]="p.status" /></div>
                <ol>@for (i of p.items; track i.drugCode) { <li>{{ i.drugName }}, <b>{{ i.quantity }} {{ i.unit }}</b><small class="muted">{{ i.dosage }}</small></li> }</ol>
                @if (p.advice) { <p>Lời dặn: {{ p.advice }}</p> } @if (p.allergyOverrideReason) { <p class="alert">Vẫn kê dù có dị ứng: {{ p.allergyOverrideReason }}</p> }
                @if (p.cancelReason) { <p class="muted">Lý do hủy: {{ p.cancelReason }}</p> }</div>
            } @empty { <p class="muted">Chưa kê đơn.</p> }
            @if (writable()) {
              <app-picker path="/emr/drugs" label="Thêm thuốc: tìm tên hoặc hoạt chất" (picked)="addDrug($event)" />
              @if (rx().length) {
                <form (ngSubmit)="prescribe()">
                  @for (l of rx(); track l.drug.code; let i = $index) {
                    <div class="line"><div><b>{{ l.drug.name }}</b><small [class.allergic]="allergyTo(l.drug)">{{ l.drug.activeIngredient }}@if (allergyTo(l.drug); as a) { - người bệnh dị ứng {{ a }}}</small>
                        @if (stock().get(l.drug.code); as left) { <small [class.allergic]="(l.quantity ?? 0) > left">{{ (l.quantity ?? 0) > left ? 'Không đủ, kho chỉ còn' : 'Kho còn' }} {{ left }} {{ l.drug.unit }}</small> }
                        @else if (stock().has(l.drug.code)) { <small class="allergic">Kho đã hết thuốc này</small> }</div>
                      <input type="number" min="1" required [name]="'q' + l.drug.code" [attr.aria-label]="'Số lượng ' + l.drug.name" [placeholder]="l.drug.unit" [(ngModel)]="l.quantity" />
                      <input required [name]="'d' + l.drug.code" [attr.aria-label]="'Liều dùng ' + l.drug.name" placeholder="Liều dùng, ví dụ: sáng 1 viên sau ăn" [(ngModel)]="l.dosage" />
                      <button type="button" class="link danger" [attr.aria-label]="'Bỏ ' + l.drug.name" (click)="removeDrug(i)">Bỏ</button></div>
                  }
                  @if (hasAllergy()) { <label class="gap">Lý do vẫn kê thuốc người bệnh dị ứng<input name="override" required [(ngModel)]="override" /></label> }
                  <label class="gap">Lời dặn<input name="advice" [(ngModel)]="advice" /></label>
                  <div class="actions"><button class="primary" [disabled]="ui.busy()">Gửi đơn thuốc</button></div>
                </form>
              }
            }
          </section>

          @if (writable()) { <section class="panel row between"><span>Sau khi ký, nội dung không sửa được nữa, chỉ có thể ghi bổ sung.</span><button type="button" class="primary" [disabled]="ui.busy()" (click)="sign()">Ký bệnh án</button></section> }
          @if (r.status === 'Signed') {
            <section class="panel"><h2>Bổ sung sau ký</h2>
              @for (a of r.addenda; track a.createdAt) { <p>{{ a.content }}<br /><small class="muted">{{ a.author }}, {{ a.createdAt | vnTime }}</small></p> } @empty { <p class="muted">Chưa có bổ sung.</p> }
              @if (doctor()) { <form (ngSubmit)="addAddendum()"><label>Nội dung bổ sung<textarea name="addendum" required [(ngModel)]="addendum"></textarea></label><div class="actions"><button [disabled]="ui.busy() || !addendum().trim()">Ghi bổ sung</button></div></form> }
            </section>
          }
        </div>
      </div>
    } @else { <p class="empty">{{ loading() ? 'Đang mở bệnh án...' : 'Không mở được bệnh án.' }} <a routerLink="/kham-benh">Về danh sách khám</a></p> }
  `,
  styles: `
    .patient { position: sticky; top: 0; z-index: 4; display: flex; align-items: center; gap: 10px 20px; flex-wrap: wrap; background: var(--surface); border: 1px solid var(--line); border-radius: 10px; padding: 12px 20px; margin-bottom: 12px }
    .right { margin-left: auto } .between { justify-content: space-between } .hash { display: block; overflow-wrap: anywhere }
    .tight { grid-template-columns: repeat(auto-fit, minmax(140px, 1fr)); margin: 0 } .stack { display: grid; gap: 14px } .sub { display: block; font-size: 13px; color: var(--muted); margin-bottom: 4px }
    .diagnoses, .history { list-style: none; margin: 8px 0 0; padding: 0 } .diagnoses li { display: flex; align-items: center; gap: 12px; padding: 4px 0 } .diagnoses label { flex: 1 }
    .history li { padding: 6px 0 } .history small, .rx small, .line small { display: block }
    .result { white-space: pre-wrap; background: #f5f9f8; border-radius: 6px; padding: 8px 12px; margin: 8px 0 0 }
    details { margin-top: 12px } summary { cursor: pointer; color: var(--accent); font-weight: 600 } .services { display: grid; grid-template-columns: repeat(auto-fill, minmax(230px, 1fr)); gap: 8px 14px; margin-top: 12px }
    .rx { border-bottom: 1px solid var(--line); margin-bottom: 14px; padding-bottom: 6px } ol { margin: 8px 0; padding-left: 22px }
    .line { display: grid; grid-template-columns: minmax(0, 1fr) 90px minmax(0, 1.4fr) auto; gap: 10px; align-items: start; padding: 10px 0; border-bottom: 1px solid #e8eeee } .line small { color: var(--muted) } .line .allergic { color: var(--bad); font-weight: 600 }
    .gap { margin-top: 12px }
    @media (max-width: 700px) { .patient { position: static } .line { grid-template-columns: 1fr 90px } }
  `,
})
export class EncounterRecord {
  private api = inject(Api);
  private session = inject(Session);
  protected readonly ui = inject(Ui);
  readonly id = input.required<string>();
  protected readonly vitalFields = VITALS;

  protected readonly loading = signal(true);
  protected readonly record = signal<EncounterDetail | null>(null);
  protected readonly history = signal<EncounterSummary[]>([]);
  protected readonly services = signal<Catalogs['services']>([]);
  protected readonly vitals = signal(noVitals());
  protected readonly exam = signal({ history: '', physicalExam: '', treatmentPlan: '' });
  protected readonly diagnoses = signal<Diagnosis[]>([]);
  protected readonly dirty = signal(false);
  protected readonly chosen = signal<ReadonlySet<string>>(new Set());
  protected readonly rx = signal<RxLine[]>([]);
  /** Số còn có thể kê, chỉ để tham khảo khi soạn; máy chủ giữ thuốc thật lúc gửi đơn. */
  protected readonly stock = signal<ReadonlyMap<string, number>>(new Map());
  protected readonly advice = signal('');
  protected readonly override = signal('');
  protected readonly addendum = signal('');

  protected readonly doctor = () => this.session.can('Doctor');
  protected readonly open = computed(() => ['Registered', 'InProgress'].includes(this.record()?.status ?? ''));
  protected readonly writable = computed(() => this.record()?.status === 'InProgress' && this.session.can('Doctor'));
  protected readonly hasAllergy = computed(() => this.rx().some(l => this.allergyTo(l.drug)));

  constructor() {
    void this.ui.load(async () => this.services.set((await this.api.get<Catalogs>('/emr/catalogs')).services.filter(s => s.category !== 'Exam')));
    // Router dùng lại component khi chuyển giữa hai bệnh án, nên phải mở lại theo id.
    effect(() => {
      this.id();
      untracked(() => void this.openRecord());
    });
  }

  private async openRecord() {
    this.record.set(null);
    this.rx.set([]);
    this.chosen.set(new Set());
    for (const field of [this.advice, this.override, this.addendum]) field.set('');
    this.loading.set(true);
    await this.ui.load(async () => {
      await this.load();
      this.resetForms();
    });
    this.loading.set(false);
  }

  private get path() { return '/emr/encounters/' + this.id(); }

  /** Chỉ thay dữ liệu hiển thị; nội dung bác sĩ đang gõ dở được giữ nguyên. */
  private async load() {
    const id = this.id();
    const r = await this.api.get<EncounterDetail>(this.path);
    if (id !== this.id()) return;
    this.record.set(r);
    this.history.set((await this.api.get<EncounterSummary[]>('/emr/encounters', { patientId: r.patient.id })).filter(h => h.id !== r.id && h.status !== 'Cancelled'));
  }
  private resetForms() {
    const r = this.record();
    if (!r) return;
    this.vitals.set({ ...noVitals(), ...r.vitals });
    this.exam.set({ history: r.history ?? '', physicalExam: r.physicalExam ?? '', treatmentPlan: r.treatmentPlan ?? '' });
    this.diagnoses.set(r.diagnoses);
    this.dirty.set(false);
  }
  /** Lưu phần khám nếu còn thay đổi, để kê đơn và ký luôn dựa trên nội dung mới nhất. */
  private async flushExam() {
    if (!this.dirty()) return;
    await this.api.put(this.path + '/examination', { ...this.exam(), diagnoses: this.diagnoses() });
    this.dirty.set(false);
  }
  private act(work: () => Promise<unknown>, done: string) {
    return this.ui.run(async () => { await work(); await this.load(); }, done);
  }

  protected refresh() { void this.ui.run(async () => { await this.load(); if (!this.dirty()) this.resetForms(); }); }
  protected start() { void this.act(() => this.api.post(this.path + '/start'), 'Đã bắt đầu khám'); }
  protected saveVitals() { void this.act(() => this.api.put(this.path + '/vitals', this.vitals()), 'Đã lưu sinh hiệu'); }
  protected saveExam() { void this.act(() => this.flushExam(), 'Đã lưu khám bệnh'); }

  protected addDiagnosis(icd: Icd) {
    if (this.diagnoses().some(d => d.icdCode === icd.code)) return;
    this.diagnoses.update(d => [...d, { icdCode: icd.code, name: icd.name, isPrimary: !d.length }]);
    this.dirty.set(true);
  }
  protected setPrimary(code: string) {
    this.diagnoses.update(list => list.map(d => ({ ...d, isPrimary: d.icdCode === code })));
    this.dirty.set(true);
  }
  protected removeDiagnosis(code: string) {
    this.diagnoses.update(list => {
      const rest = list.filter(d => d.icdCode !== code);
      return rest.some(d => d.isPrimary) ? rest : rest.map((d, i) => ({ ...d, isPrimary: i === 0 }));
    });
    this.dirty.set(true);
  }

  protected toggle(code: string) {
    this.chosen.update(set => { const next = new Set(set); if (!next.delete(code)) next.add(code); return next; });
  }
  protected orderServices() {
    void this.act(async () => { await this.api.post(this.path + '/orders', { serviceCodes: [...this.chosen()] }); this.chosen.set(new Set()); }, 'Đã gửi chỉ định');
  }
  protected async cancelOrder(o: ServiceOrder) {
    const text = o.status === 'Paid' ? 'Người bệnh đã trả tiền; khoản này sẽ chuyển sang chờ hoàn.' : undefined;
    if ((await this.ui.ask({ title: `Hủy chỉ định ${o.serviceName}?`, text, action: 'Hủy chỉ định', danger: true })) === null) return;
    void this.act(() => this.api.post(`/emr/service-orders/${o.id}/cancel`), 'Đã hủy chỉ định');
  }

  /** Cảnh báo sớm trên giao diện; máy chủ kiểm tra lại khi gửi đơn. */
  protected allergyTo(drug: DrugRef) {
    const ingredient = drug.activeIngredient.toLowerCase();
    return this.record()?.patient.allergies.find(a => ingredient.includes(a.toLowerCase()) || a.toLowerCase().includes(ingredient));
  }
  protected addDrug(drug: DrugRef) {
    if (this.rx().some(l => l.drug.code === drug.code)) return;
    this.rx.update(l => [...l, { drug, quantity: null, dosage: '' }]);
    void this.refreshStock();
  }
  private async refreshStock() {
    const codes = this.rx().map(l => l.drug.code);
    if (!codes.length) return;
    // Không xem được tồn kho thì vẫn soạn đơn được; lúc gửi máy chủ sẽ kiểm tra.
    const list = await this.api.get<{ code: string; available: number }[]>('/pha/availability', { codes }).catch(() => []);
    this.stock.set(new Map(list.map(x => [x.code, x.available])));
  }
  protected removeDrug(index: number) { this.rx.update(l => l.filter((_, i) => i !== index)); }
  protected async prescribe() {
    const saved = await this.act(async () => {
      await this.flushExam();
      await this.api.post(this.path + '/prescriptions', {
        items: this.rx().map(l => ({ drugCode: l.drug.code, quantity: l.quantity ?? 0, dosage: l.dosage })), advice: this.advice(), allergyOverrideReason: this.override(),
      });
      this.rx.set([]);
      this.advice.set('');
      this.override.set('');
    }, 'Đã lưu đơn, kho đã giữ thuốc');
    if (!saved) await this.refreshStock();
  }

  protected async sign() {
    if (this.rx().length) return this.ui.notify('Đơn thuốc đang soạn chưa gửi. Gửi đơn hoặc bỏ thuốc trước khi ký.', true);
    if ((await this.ui.ask({ title: 'Ký bệnh án?', text: 'Nội dung sẽ bị khóa. Sau đó chỉ có thể ghi bổ sung.', action: 'Ký bệnh án' })) === null) return;
    void this.act(async () => { await this.flushExam(); await this.api.post(this.path + '/sign'); }, 'Đã ký bệnh án');
  }
  protected addAddendum() {
    void this.act(async () => { await this.api.post(this.path + '/addenda', { content: this.addendum() }); this.addendum.set(''); }, 'Đã ghi bổ sung');
  }
}
