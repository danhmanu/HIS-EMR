import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { LabelPipe } from './core/format';
import { Role } from './core/models';
import { Session } from './core/session';

const MENU: { path: string; name: string; roles: Role[] }[] = [
  { path: '/tiep-don', name: 'Tiếp đón', roles: ['Receptionist'] },
  { path: '/kham-benh', name: 'Khám bệnh', roles: ['Doctor', 'Nurse', 'Receptionist'] },
  { path: '/can-lam-sang', name: 'Cận lâm sàng', roles: ['Technician'] },
  { path: '/cap-thuoc', name: 'Cấp thuốc', roles: ['Pharmacist'] },
  { path: '/kho-duoc', name: 'Kho dược', roles: ['Pharmacist'] },
  { path: '/vien-phi', name: 'Viện phí', roles: ['Cashier'] },
  { path: '/bang-gia', name: 'Bảng giá', roles: ['Cashier'] },
];

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, LabelPipe],
  template: `
    <header>
      <a class="brand" routerLink="/">HIS</a>
      <nav aria-label="Phân hệ">
        @for (m of menu; track m.path) { <a [routerLink]="m.path" routerLinkActive="on" ariaCurrentWhenActive="page">{{ m.name }}</a> }
      </nav>
      <div class="me"><span>{{ session.user()?.fullName }} <small>{{ session.user()?.role ?? '' | label }}</small></span>
        <button type="button" (click)="session.logout()">Đăng xuất</button></div>
    </header>
    <main><router-outlet /></main>
  `,
  styles: `
    header { display: flex; align-items: center; gap: 8px 24px; flex-wrap: wrap; padding: 0 24px; background: var(--ink); color: #dfeceb }
    .brand { font-weight: 700; font-size: 18px; letter-spacing: .02em; color: #fff; padding: 12px 0; text-decoration: none }
    nav { display: flex; flex: 1; flex-wrap: wrap }
    nav a { padding: 14px 14px 11px; color: #b9d0cf; text-decoration: none; white-space: nowrap; border-bottom: 3px solid transparent }
    nav a:hover { color: #fff } nav a.on { color: #fff; border-color: #5cc8bd }
    .me { display: flex; align-items: center; gap: 12px } .me small { color: #9dbab8; margin-left: 4px }
    .me button { background: transparent; color: inherit; border-color: #4a6b6e }
    main { padding: 24px; max-width: 1440px; margin: 0 auto }
    @media (max-width: 700px) { header { padding: 0 12px } nav { order: 3; flex-basis: 100%; flex-wrap: nowrap; overflow-x: auto; scrollbar-width: none } .me { margin-left: auto } main { padding: 16px 12px } }
  `,
})
export class Shell {
  protected readonly session = inject(Session);
  protected readonly menu = MENU.filter(m => this.session.can(...m.roles));
}
