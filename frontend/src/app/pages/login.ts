import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { errorText } from '../core/api';
import { Session } from '../core/session';

@Component({
  imports: [FormsModule],
  template: `
    <form class="panel" (ngSubmit)="submit()">
      <h1>Hệ thống quản lý bệnh viện</h1>
      <p class="muted">Đăng nhập bằng tài khoản được cấp.</p>
      <label>Tên đăng nhập<input name="userName" autocomplete="username" required autofocus [(ngModel)]="userName" /></label>
      <label>Mật khẩu<input name="password" type="password" autocomplete="current-password" required [(ngModel)]="password" /></label>
      @if (error()) { <p class="alert" role="alert">{{ error() }}</p> }
      <button class="primary" [disabled]="busy()">{{ busy() ? 'Đang đăng nhập...' : 'Đăng nhập' }}</button>
    </form>
  `,
  styles: `
    :host { display: grid; place-items: center; min-height: 100vh; padding: 16px; background: var(--ink) }
    form { width: min(400px, 100%); display: grid; gap: 14px; padding: 28px; margin: 0 } p { margin: 0 }
  `,
})
export class Login {
  private session = inject(Session);
  protected readonly userName = signal('');
  protected readonly password = signal('');
  protected readonly error = signal('');
  protected readonly busy = signal(false);

  protected async submit() {
    this.busy.set(true);
    this.error.set('');
    try {
      await this.session.login(this.userName(), this.password());
    } catch (e) {
      this.error.set(errorText(e));
    } finally {
      this.busy.set(false);
    }
  }
}
