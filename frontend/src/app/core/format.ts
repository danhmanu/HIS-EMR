import { Component, Pipe, PipeTransform, computed, input } from '@angular/core';

const money = new Intl.NumberFormat('vi-VN');
@Pipe({ name: 'vnd' })
export class VndPipe implements PipeTransform {
  transform = (v: number | null | undefined) => (v == null ? '' : money.format(v) + ' đ');
}

const dateTime = new Intl.DateTimeFormat('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh', hour: '2-digit', minute: '2-digit', day: '2-digit', month: '2-digit', year: 'numeric' });
/** Ngày giờ (UTC từ máy chủ) sang giờ Việt Nam. */
@Pipe({ name: 'vnTime' })
export class VnTimePipe implements PipeTransform {
  transform = (v: string | null | undefined) => (v ? dateTime.format(new Date(v)) : '');
}

/** Ngày thuần yyyy-MM-dd sang dd/MM/yyyy, không qua múi giờ. */
@Pipe({ name: 'vnDate' })
export class VnDatePipe implements PipeTransform {
  transform = (v: string | null | undefined) => (v ? v.split('-').reverse().join('/') : '');
}

/** Ngày hôm nay theo giờ Việt Nam, dạng yyyy-MM-dd. */
export const today = () => new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Ho_Chi_Minh' }).format(new Date());

/** Dưới 72 tháng ghi theo tháng, theo thói quen ghi tuổi của bệnh nhi. */
export function age(dateOfBirth: string) {
  const [y, m, d] = dateOfBirth.split('-').map(Number);
  const [ty, tm, td] = today().split('-').map(Number);
  const months = (ty - y) * 12 + tm - m - (td < d ? 1 : 0);
  return months < 72 ? `${months} tháng` : `${Math.floor(months / 12)} tuổi`;
}

@Pipe({ name: 'person' })
export class PersonPipe implements PipeTransform {
  transform = (p: { gender: string; dateOfBirth: string }) => `${LABELS[p.gender]}, ${age(p.dateOfBirth)}`;
}

export const LABELS: Record<string, string> = {
  Male: 'Nam', Female: 'Nữ', Other: 'Khác',
  Admin: 'Quản trị', Receptionist: 'Tiếp đón', Nurse: 'Điều dưỡng', Doctor: 'Bác sĩ', Technician: 'Kỹ thuật viên', Pharmacist: 'Dược sĩ', Cashier: 'Thu ngân',
  Registered: 'Chờ khám', InProgress: 'Đang khám', Signed: 'Đã ký', Cancelled: 'Đã hủy',
  Ordered: 'Chờ thu tiền', Paid: 'Đã thu tiền', Completed: 'Có kết quả', Issued: 'Chờ thu tiền', Dispensed: 'Đã cấp thuốc',
  OutOfStock: 'Thiếu thuốc', AwaitingPayment: 'Chờ thu tiền', ReadyToDispense: 'Chờ cấp thuốc',
  Pending: 'Chưa thu', Voided: 'Đã hủy', RefundDue: 'Chờ hoàn', Refunded: 'Đã hoàn',
  Laboratory: 'Xét nghiệm', Imaging: 'Chẩn đoán hình ảnh', Procedure: 'Thủ thuật', Exam: 'Khám', Service: 'Dịch vụ', Drug: 'Thuốc',
  Cash: 'Tiền mặt', Card: 'Thẻ', Transfer: 'Chuyển khoản', Payment: 'Thu', Refund: 'Hoàn', Receipt: 'Nhập', Dispense: 'Xuất',
};
@Pipe({ name: 'label' })
export class LabelPipe implements PipeTransform {
  transform = (v: string) => LABELS[v] ?? v;
}

const TONES: Record<string, string> = {
  InProgress: 'info', ReadyToDispense: 'info', Paid: 'info', Signed: 'good', Completed: 'good', Dispensed: 'good',
  OutOfStock: 'bad', RefundDue: 'bad', Registered: 'warn', Ordered: 'warn', Issued: 'warn', AwaitingPayment: 'warn', Pending: 'warn',
};
@Component({ selector: 'app-status', template: `<span class="status" [class]="tone()">{{ text() }}</span>` })
export class Status {
  readonly value = input.required<string>();
  protected readonly text = computed(() => LABELS[this.value()] ?? this.value());
  protected readonly tone = computed(() => TONES[this.value()] ?? 'mute');
}
