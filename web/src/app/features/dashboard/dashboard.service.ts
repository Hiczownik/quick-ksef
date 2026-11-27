import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';

/** Net and gross sales of one month, by issue date. `month` is its first day ("2026-11-01"). */
export interface MonthlyRevenue {
  readonly month: string;
  readonly net: number;
  readonly gross: number;
  readonly invoiceCount: number;
}

export interface InvoiceTotal {
  readonly count: number;
  readonly gross: number;
}

export interface OverdueInvoice {
  readonly id: string;
  readonly number: string;
  readonly buyerName: string;
  readonly dueDate: string;
  readonly daysOverdue: number;
  readonly gross: number;
}

/** GET /api/dashboard. */
export interface Dashboard {
  readonly currency: string;
  /** Today in Poland, as the server counted overdue days. */
  readonly today: string;
  /** The last 12 months, oldest first; months without sales are zeros. */
  readonly months: readonly MonthlyRevenue[];
  /** All unpaid issued invoices, overdue ones included. */
  readonly unpaid: InvoiceTotal;
  readonly overdue: InvoiceTotal;
  /** The longest overdue first (at most 5). */
  readonly mostOverdue: readonly OverdueInvoice[];
  /** Issued invoices never sent to KSeF, failed, or rejected. */
  readonly notInKsef: number;
  readonly drafts: number;
}

@Injectable({ providedIn: 'root' })
export class DashboardService {
  private readonly http = inject(HttpClient);

  get(): Promise<Dashboard> {
    return firstValueFrom(this.http.get<Dashboard>('/api/dashboard'));
  }
}
