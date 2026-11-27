import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { todayInPoland } from '../../shared/dates';
import { Invoice, InvoiceKind, InvoiceStatus, PaymentFilter } from './invoices.service';

/** Where an issued invoice's payment stands. The same three values as the list's payment filter. */
export const PaymentState = PaymentFilter;
export type PaymentState = PaymentFilter;

const LABELS: Readonly<Record<PaymentState, string>> = {
  Paid: 'Paid',
  Unpaid: 'Unpaid',
  Overdue: 'Overdue',
};

/** What the payment state is worked out from; `kind` is missing on old rows and means a regular invoice. */
type PaymentFacts = Pick<Invoice, 'status' | 'paidOn' | 'dueDate'> & {
  readonly kind?: InvoiceKind;
};

/**
 * The payment state of an invoice, or null for a draft (not an invoice yet, nothing to pay) and for a correction
 * (payments are tracked on the invoice it corrects).
 * Overdue is the API's rule too (Invoice.IsOverdue): unpaid after the due date, counted in Polish calendar days.
 * Dates are "yyyy-MM-dd" strings, so comparing them as text compares the days.
 */
export function paymentStateOf(
  invoice: PaymentFacts,
  today: string = todayInPoland(),
): PaymentState | null {
  if (invoice.status !== InvoiceStatus.Issued || invoice.kind === InvoiceKind.Correction) {
    return null;
  }
  if (invoice.paidOn) {
    return PaymentState.Paid;
  }
  return invoice.dueDate < today ? PaymentState.Overdue : PaymentState.Unpaid;
}

/** A small colored badge with the payment state of an issued invoice; nothing for a draft. */
@Component({
  selector: 'app-payment-status',
  template: `@if (state(); as current) {
    <span class="payment" [class]="current.toLowerCase()">{{ label(current) }}</span>
  }`,
  styles: `
    .payment {
      display: inline-block;
      padding: 2px 10px;
      border-radius: 12px;
      font: var(--mat-sys-label-medium);
    }
    .paid {
      background: var(--mat-sys-tertiary-container);
      color: var(--mat-sys-on-tertiary-container);
    }
    .unpaid {
      background: var(--mat-sys-surface-container-highest);
      color: var(--mat-sys-on-surface-variant);
    }
    .overdue {
      background: var(--mat-sys-error-container);
      color: var(--mat-sys-on-error-container);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PaymentStatusBadge {
  readonly invoice = input.required<PaymentFacts>();

  protected readonly state = computed(() => paymentStateOf(this.invoice()));

  protected label(state: PaymentState): string {
    return LABELS[state];
  }
}
