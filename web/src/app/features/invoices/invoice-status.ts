import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { InvoiceStatus } from './invoices.service';

const LABELS: Readonly<Record<InvoiceStatus, string>> = {
  Draft: 'Draft',
  Issued: 'Issued',
};

/** A small colored badge with the invoice status, used in the list and on the invoice page. */
@Component({
  selector: 'app-invoice-status',
  template: `<span class="status" [class]="status().toLowerCase()">{{ label() }}</span>`,
  styles: `
    .status {
      display: inline-block;
      padding: 2px 10px;
      border-radius: 12px;
      font: var(--mat-sys-label-medium);
    }
    .draft {
      background: var(--mat-sys-surface-container-highest);
      color: var(--mat-sys-on-surface-variant);
    }
    .issued {
      background: var(--mat-sys-primary-container);
      color: var(--mat-sys-on-primary-container);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class InvoiceStatusBadge {
  readonly status = input.required<InvoiceStatus>();

  protected label(): string {
    return LABELS[this.status()];
  }
}
