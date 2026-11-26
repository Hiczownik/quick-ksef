import { Routes } from '@angular/router';
import { authGuard, guestGuard } from './core/auth/auth.guards';

// Every page is lazy-loaded: its code is downloaded only when the user first opens it.
export const routes: Routes = [
  {
    path: 'login',
    canActivate: [guestGuard],
    title: 'Log in · QuickKsef',
    loadComponent: async () => (await import('./features/auth/login/login')).Login,
  },
  {
    path: 'register',
    canActivate: [guestGuard],
    title: 'Create account · QuickKsef',
    loadComponent: async () => (await import('./features/auth/register/register')).Register,
  },
  {
    path: '',
    canActivate: [authGuard],
    loadComponent: async () => (await import('./layout/shell/shell')).Shell,
    children: [
      {
        path: '',
        title: 'QuickKsef',
        loadComponent: async () => (await import('./features/home/home')).Home,
      },
      {
        path: 'company',
        title: 'Company profile · QuickKsef',
        loadComponent: async () => (await import('./features/company/company-page')).CompanyPage,
      },
      {
        path: 'contractors',
        title: 'Contractors · QuickKsef',
        loadComponent: async () =>
          (await import('./features/contractors/contractor-list/contractor-list')).ContractorList,
      },
      {
        path: 'contractors/new',
        title: 'Add contractor · QuickKsef',
        loadComponent: async () =>
          (await import('./features/contractors/contractor-form/contractor-form')).ContractorForm,
      },
      {
        path: 'contractors/:id',
        title: 'Edit contractor · QuickKsef',
        loadComponent: async () =>
          (await import('./features/contractors/contractor-form/contractor-form')).ContractorForm,
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
