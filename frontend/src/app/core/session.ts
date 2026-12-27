import { HttpClient, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, firstValueFrom, throwError } from 'rxjs';
import { Role } from './models';

interface User { token: string; expiresAt: string; userName: string; fullName: string; role: Role }

const KEY = 'his.user';
const HOME: Record<Role, string> = {
  Admin: '/kham-benh', Receptionist: '/tiep-don', Nurse: '/kham-benh', Doctor: '/kham-benh',
  Technician: '/can-lam-sang', Pharmacist: '/cap-thuoc', Cashier: '/vien-phi',
};

function restore(): User | null {
  try {
    const user = JSON.parse(sessionStorage.getItem(KEY) ?? 'null') as User | null;
    return user && new Date(user.expiresAt) > new Date() ? user : null;
  } catch {
    return null;
  }
}

/** Phiên đăng nhập. Phân quyền thật nằm ở backend; ở đây chỉ để ẩn/hiện giao diện. */
@Injectable({ providedIn: 'root' })
export class Session {
  private http = inject(HttpClient);
  private router = inject(Router);
  readonly user = signal(restore());
  readonly home = computed(() => (this.user() ? HOME[this.user()!.role] : '/dang-nhap'));

  can(...roles: Role[]) {
    const role = this.user()?.role;
    return !!role && (role === 'Admin' || roles.includes(role));
  }

  async login(userName: string, password: string) {
    const user = await firstValueFrom(this.http.post<User>('/api/auth/login', { userName, password }));
    sessionStorage.setItem(KEY, JSON.stringify(user));
    this.user.set(user);
    await this.router.navigateByUrl(this.home());
  }

  logout() {
    sessionStorage.removeItem(KEY);
    this.user.set(null);
    void this.router.navigateByUrl('/dang-nhap');
  }
}

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const session = inject(Session);
  const token = session.user()?.token;
  return next(token ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req).pipe(
    catchError((e: HttpErrorResponse) => {
      if (e.status === 401 && token) session.logout();
      return throwError(() => e);
    }),
  );
};

export const allow = (...roles: Role[]): CanActivateFn => () => {
  const session = inject(Session);
  return session.can(...roles) || inject(Router).parseUrl(session.home());
};
