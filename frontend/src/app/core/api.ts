import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { DestroyRef, Injectable, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

type Query = Record<string, string | number | boolean | string[] | null | undefined>;

@Injectable({ providedIn: 'root' })
export class Api {
  private http = inject(HttpClient);

  get<T>(path: string, query: Query = {}) {
    const params = Object.fromEntries(Object.entries(query).filter(([, v]) => v !== null && v !== undefined && v !== '')) as Record<string, string>;
    return firstValueFrom(this.http.get<T>('/api' + path, { params }));
  }
  post<T = unknown>(path: string, body: unknown = {}) {
    return firstValueFrom(this.http.post<T>('/api' + path, body));
  }
  put<T = unknown>(path: string, body: unknown) {
    return firstValueFrom(this.http.put<T>('/api' + path, body));
  }
}

export interface Question { title: string; text?: string; action: string; danger?: boolean; input?: string }

/** Thông báo, hộp thoại xác nhận và trạng thái đang xử lý dùng chung. */
@Injectable({ providedIn: 'root' })
export class Ui {
  readonly toasts = signal<{ id: number; text: string; error: boolean }[]>([]);
  readonly question = signal<Question | null>(null);
  readonly busy = signal(false);
  private answer?: (value: string | null) => void;
  private nextId = 1;

  notify(text: string, error = false) {
    const id = this.nextId++;
    this.toasts.update(t => [...t, { id, text, error }]);
    setTimeout(() => this.dismiss(id), error ? 9000 : 3500);
  }
  dismiss(id: number) {
    this.toasts.update(t => t.filter(x => x.id !== id));
  }

  /** Trả về nội dung nhập (chuỗi rỗng nếu không có ô nhập), hoặc null nếu người dùng hủy. */
  ask(question: Question) {
    this.question.set(question);
    return new Promise<string | null>(resolve => (this.answer = resolve));
  }
  reply(value: string | null) {
    this.question.set(null);
    this.answer?.(value);
    this.answer = undefined;
  }

  /** Tải dữ liệu khi mở trang; không phụ thuộc thao tác khác đang chạy. */
  async load(work: () => Promise<unknown>) {
    try {
      await work();
    } catch (e) {
      this.notify(errorText(e), true);
    }
  }

  /** Chạy một thao tác, khóa nút trong lúc chờ và báo kết quả. Trả về false nếu lỗi. */
  async run(work: () => Promise<unknown>, done?: string) {
    if (this.busy()) return false;
    this.busy.set(true);
    try {
      await work();
      if (done) this.notify(done);
      return true;
    } catch (e) {
      this.notify(errorText(e), true);
      return false;
    } finally {
      this.busy.set(false);
    }
  }
}

export function errorText(e: unknown) {
  if (e instanceof HttpErrorResponse) {
    if (e.status === 0 || e.status === 502 || e.status === 504) return 'Không kết nối được máy chủ. Kiểm tra mạng rồi thử lại.';
    if (e.status === 403) return 'Tài khoản của bạn không có quyền làm việc này.';
    return e.error?.title ?? 'Có lỗi xảy ra. Vui lòng thử lại.';
  }
  console.error(e);
  return 'Có lỗi xảy ra. Vui lòng thử lại.';
}

/** Tải ngay rồi tự tải lại mỗi 5 giây khi trang đang hiển thị. Gọi trong constructor của component. */
export function poll(load: () => Promise<unknown>) {
  const ui = inject(Ui);
  let failing = false;
  const tick = async () => {
    if (document.hidden) return;
    try {
      await load();
      failing = false;
    } catch (e) {
      if (!failing) ui.notify(errorText(e), true);
      failing = true;
    }
  };
  void tick();
  const timer = setInterval(tick, 5000);
  inject(DestroyRef).onDestroy(() => clearInterval(timer));
}
