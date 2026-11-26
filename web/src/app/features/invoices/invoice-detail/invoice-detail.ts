import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  OnInit,
  signal,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSnackBar } from '@angular/material/snack-bar';
import { Router, RouterLink } from '@angular/router';
import { toProblemDetails } from '../../../core/api/problem-details';
import { confirm } from '../../../shared/confirm-dialog/confirm-dialog';
import { saveFile } from '../../../shared/download';
import { formatBankAccount } from '../../../shared/forms/polish-validators';
import { formatAmount, formatQuantity } from '../../../shared/money/decimal';
import { VAT_RATES } from '../invoice-totals';
import { InvoiceStatusBadge } from '../invoice-status';
import {
  Invoice,
  InvoiceParty,
  InvoicesService,
  InvoiceStatus,
  PaymentMethod,
} from '../invoices.service';

const PAYMENT_LABELS: Readonly<Record<PaymentMethod, string>> = {
  Transfer: 'Bank transfer',
  Cash: 'Cash',
};

/** One invoice: everything that will be on the PDF, plus the actions allowed in its status. */
@Component({
  selector: 'app-invoice-detail',
  imports: [
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatIconModule,
    MatProgressBarModule,
    InvoiceStatusBadge,
  ],
  templateUrl: './invoice-detail.html',
  styleUrl: './invoice-detail.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class InvoiceDetail implements OnInit {
  private readonly invoices = inject(InvoicesService);
  private readonly dialog = inject(MatDialog);
  private readonly snackBar = inject(MatSnackBar);
  private readonly router = inject(Router);

  readonly id = input.required<string>();

  protected readonly formatAmount = formatAmount;
  protected readonly formatQuantity = formatQuantity;
  protected readonly formatBankAccount = formatBankAccount;
  protected readonly PaymentMethod = PaymentMethod;
  protected readonly invoice = signal<Invoice | null>(null);
  protected readonly loading = signal(true);
  /** An action (issue, delete, PDF) is running; the buttons are disabled meanwhile. */
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly isDraft = computed(() => this.invoice()?.status === InvoiceStatus.Draft);
  protected readonly title = computed(() => {
    const invoice = this.invoice();
    return invoice?.number ? `Invoice ${invoice.number}` : 'Draft invoice';
  });

  protected readonly parties = computed((): readonly { title: string; data: InvoiceParty }[] => {
    const invoice = this.invoice();
    return invoice
      ? [
          { title: 'Seller', data: invoice.seller },
          { title: 'Buyer', data: invoice.buyer },
        ]
      : [];
  });

  async ngOnInit(): Promise<void> {
    try {
      this.invoice.set(await this.invoices.get(this.id()));
    } catch (error) {
      this.error.set(toProblemDetails(error).title);
    } finally {
      this.loading.set(false);
    }
  }

  protected paymentLabel(method: PaymentMethod): string {
    return PAYMENT_LABELS[method];
  }

  protected vatRateLabel(code: string): string {
    return VAT_RATES.find((rate) => rate.code === code)?.label ?? code;
  }

  protected async issue(): Promise<void> {
    const confirmed = await confirm(this.dialog, {
      title: 'Issue this invoice?',
      message:
        "It gets the next number and today's date as the issue date. After that it can't be changed or deleted.",
      confirmLabel: 'Issue',
    });
    if (confirmed) {
      await this.run(async () => {
        const issued = await this.invoices.issue(this.id());
        this.invoice.set(issued);
        this.snackBar.open(`Invoice ${issued.number} issued.`);
      });
    }
  }

  protected async delete(): Promise<void> {
    const confirmed = await confirm(this.dialog, {
      title: 'Delete this draft?',
      message:
        'The draft will be removed. Issued invoices are never deleted, so the numbering stays without gaps.',
      confirmLabel: 'Delete',
    });
    if (confirmed) {
      await this.run(async () => {
        await this.invoices.delete(this.id());
        this.snackBar.open('Draft deleted.');
        await this.router.navigateByUrl('/invoices');
      });
    }
  }

  protected async downloadPdf(): Promise<void> {
    await this.run(async () => {
      const file = await this.invoices.downloadPdf(this.id());
      saveFile(file.content, file.fileName);
    });
  }

  protected async downloadXml(): Promise<void> {
    await this.run(async () => {
      const file = await this.invoices.downloadXml(this.id());
      saveFile(file.content, file.fileName);
    });
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await action();
    } catch (error) {
      this.error.set(toProblemDetails(error).title);
    } finally {
      this.busy.set(false);
    }
  }
}
