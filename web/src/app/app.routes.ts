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
        loadComponent: async () => (await import('./features/dashboard/dashboard')).Dashboard,
      },
      {
        path: 'invoices',
        title: 'Invoices · QuickKsef',
        loadComponent: async () =>
          (await import('./features/invoices/invoice-list/invoice-list')).InvoiceList,
      },
      {
        // Before "invoices/:id", so "new" isn't read as an id.
        path: 'invoices/new',
        title: 'New invoice · QuickKsef',
        loadComponent: async () =>
          (await import('./features/invoices/invoice-form/invoice-form')).InvoiceForm,
      },
      {
        path: 'invoices/:id',
        title: 'Invoice · QuickKsef',
        loadComponent: async () =>
          (await import('./features/invoices/invoice-detail/invoice-detail')).InvoiceDetail,
      },
      {
        path: 'invoices/:id/edit',
        title: 'Edit draft · QuickKsef',
        loadComponent: async () =>
          (await import('./features/invoices/invoice-form/invoice-form')).InvoiceForm,
      },
      {
        path: 'invoices/:id/correction',
        title: 'Correction · QuickKsef',
        loadComponent: async () =>
          (await import('./features/invoices/correction-form/correction-form')).CorrectionForm,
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
