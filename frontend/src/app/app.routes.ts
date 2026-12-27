import { inject } from '@angular/core';
import { Router, Routes } from '@angular/router';
import { Session, allow } from './core/session';

const home = () => inject(Router).parseUrl(inject(Session).home());

export const routes: Routes = [
  { path: 'dang-nhap', title: 'Đăng nhập - HIS', loadComponent: () => import('./pages/login').then(m => m.Login) },
  {
    path: '',
    canActivate: [() => !!inject(Session).user() || inject(Router).parseUrl('/dang-nhap')],
    loadComponent: () => import('./shell').then(m => m.Shell),
    children: [
      { path: '', pathMatch: 'full', canActivate: [home], children: [] },
      { path: 'tiep-don', title: 'Tiếp đón - HIS', canActivate: [allow('Receptionist')], loadComponent: () => import('./pages/reception').then(m => m.Reception) },
      { path: 'kham-benh', title: 'Khám bệnh - HIS', canActivate: [allow('Doctor', 'Nurse', 'Receptionist')], loadComponent: () => import('./pages/encounters').then(m => m.Encounters) },
      { path: 'kham-benh/:id', title: 'Bệnh án - HIS', canActivate: [allow('Doctor', 'Nurse')], loadComponent: () => import('./pages/encounter-record').then(m => m.EncounterRecord) },
      { path: 'can-lam-sang', title: 'Cận lâm sàng - HIS', canActivate: [allow('Technician')], loadComponent: () => import('./pages/worklist').then(m => m.Worklist) },
      { path: 'cap-thuoc', title: 'Cấp thuốc - HIS', canActivate: [allow('Pharmacist')], loadComponent: () => import('./pages/dispensing').then(m => m.Dispensing) },
      { path: 'kho-duoc', title: 'Kho dược - HIS', canActivate: [allow('Pharmacist')], loadComponent: () => import('./pages/stock').then(m => m.Stock) },
      { path: 'vien-phi', title: 'Viện phí - HIS', canActivate: [allow('Cashier')], loadComponent: () => import('./pages/billing').then(m => m.Billing) },
      { path: 'bang-gia', title: 'Bảng giá - HIS', canActivate: [allow('Cashier')], loadComponent: () => import('./pages/prices').then(m => m.Prices) },
    ],
  },
  { path: '**', canActivate: [home], children: [] },
];
