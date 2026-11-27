import { DatePipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  inject,
  input,
  OnInit,
  signal,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { Notifier } from '../../../shared/notifier';
import { Router, RouterLink } from '@angular/router';
import { applyServerErrors, toProblemDetails } from '../../../core/api/problem-details';
import { daysBetween, todayInPoland } from '../../../shared/dates';
import { errorMessage } from '../../../shared/forms/error-message';
import { confirm } from '../../../shared/confirm-dialog/confirm-dialog';
import { saveFile } from '../../../shared/download';
import { formatBankAccount } from '../../../shared/forms/polish-validators';
import { formatAmount, formatQuantity, formatRate } from '../../../shared/money/decimal';
import { PLN } from '../currencies';
import { VAT_RATES } from '../invoice-totals';
import { InvoiceStatusBadge } from '../invoice-status';
import {
  Invoice,
  InvoiceKind,
  InvoiceParty,
  InvoicesService,
  InvoiceStatus,
  KSEF_IN_PROGRESS,
  KSEF_SENDABLE,
  KsefStatus,
  PaymentMethod,
} from '../invoices.service';
import { KSEF_MESSAGES, KSEF_TONES } from '../ksef-status';
import { PaymentState, paymentStateOf, PaymentStatusBadge } from '../payment-status';
import { LinesTable } from '../invoice-lines/lines-table';

/** How often the page asks the API again while a background job is sending the invoice to KSeF. */
export const KSEF_POLL_INTERVAL_MS = 2000;

const wait = (milliseconds: number): Promise<void> =>
  new Promise((resolve) => setTimeout(resolve, milliseconds));

const plural = (count: number, one: string, many: string): string =>
  `${count} ${count === 1 ? one : many}`;

/** The payment panel's sentence for each state. */
const PAYMENT_MESSAGES: Readonly<
  Record<PaymentState, (invoice: Invoice, today: string) => string>
> = {
  Paid: (invoice) => `Paid on ${invoice.paidOn}.`,
  Unpaid: (invoice) => `Not paid yet. Due ${invoice.dueDate}.`,
  Overdue: (invoice, today) =>
    `Overdue: due ${invoice.dueDate}, ${plural(daysBetween(invoice.dueDate, today), 'day', 'days')} ago.`,
};

const PAYMENT_LABELS: Readonly<Record<PaymentMethod, string>> = {
  Transfer: 'Bank transfer',
  Cash: 'Cash',
};

/** One invoice: everything that will be on the PDF, plus the actions allowed in its status. */
@Component({
  selector: 'app-invoice-detail',
  imports: [
    DatePipe,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatIconModule,
    MatProgressBarModule,
    MatProgressSpinnerModule,
    MatFormFieldModule,
    MatInputModule,
    ReactiveFormsModule,
    InvoiceStatusBadge,
    PaymentStatusBadge,
    LinesTable,
  ],
  templateUrl: './invoice-detail.html',
  styleUrl: './invoice-detail.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class InvoiceDetail implements OnInit {
  private readonly invoices = inject(InvoicesService);
  private readonly dialog = inject(MatDialog);
  private readonly notifier = inject(Notifier);
  private readonly router = inject(Router);

  /** Stops polling when the user leaves the page. */
  private destroyed = false;
  private polling = false;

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
  protected readonly isInForeignCurrency = computed(() => {
    const invoice = this.invoice();
    return invoice !== null && invoice.currency !== PLN;
  });
  protected readonly formatRate = formatRate;

  protected readonly today = todayInPoland();
  protected readonly errorMessage = errorMessage;
  /** "Mark as paid": the day the money arrived, today unless changed. */
  protected readonly paymentForm = new FormGroup({
    paidOn: new FormControl(this.today, { nonNullable: true, validators: Validators.required }),
  });
  protected readonly paymentState = computed(() => {
    const invoice = this.invoice();
    return invoice ? paymentStateOf(invoice, this.today) : null;
  });
  protected readonly paymentMessage = computed(() => {
    const invoice = this.invoice();
    const state = this.paymentState();
    return invoice && state ? PAYMENT_MESSAGES[state](invoice, this.today) : '';
  });

  protected readonly ksefStatus = computed(() => this.invoice()?.ksef.status ?? KsefStatus.NotSent);
  protected readonly ksefMessage = computed(() => KSEF_MESSAGES[this.ksefStatus()]);
  protected readonly ksefTone = computed(() => KSEF_TONES[this.ksefStatus()]);
  protected readonly ksefInProgress = computed(() => KSEF_IN_PROGRESS.includes(this.ksefStatus()));
  protected readonly canSendToKsef = computed(
    () => !this.isDraft() && KSEF_SENDABLE.includes(this.ksefStatus()),
  );
  protected readonly sendLabel = computed(() =>
    this.ksefStatus() === KsefStatus.SendFailed ? 'Send again' : 'Send to KSeF',
  );

  constructor() {
    inject(DestroyRef).onDestroy(() => (this.destroyed = true));
  }
  protected readonly isCorrection = computed(() => this.invoice()?.kind === InvoiceKind.Correction);
  /** Issued PLN invoices can be corrected (corrections of foreign-currency invoices aren't supported yet). */
  protected readonly canCorrect = computed(() => {
    const invoice = this.invoice();
    return (
      invoice?.status === InvoiceStatus.Issued &&
      invoice.kind === InvoiceKind.Regular &&
      invoice.currency === PLN
    );
  });
  protected readonly absolute = Math.abs;

  protected readonly title = computed(() => {
    const invoice = this.invoice();
    if (this.isCorrection()) {
      return invoice?.number ? `Correction ${invoice.number}` : 'Draft correction';
    }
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
    // Opened while a background job is still working on it: keep the status up to date.
    void this.followKsef();
  }

  protected async sendToKsef(): Promise<void> {
    await this.run(async () => {
      this.invoice.set(await this.invoices.sendToKsef(this.id()));
      this.notifier.show('Sending to KSeF…');
    });
    void this.followKsef();
  }

  protected async downloadUpo(): Promise<void> {
    await this.run(async () => {
      const file = await this.invoices.downloadUpo(this.id());
      saveFile(file.content, file.fileName);
    });
  }

  /** Reloads the invoice every few seconds until the background jobs are done (and the UPO is stored). */
  private async followKsef(): Promise<void> {
    if (this.polling) {
      return;
    }
    this.polling = true;
    try {
      await this.pollKsef();
    } finally {
      this.polling = false;
    }
  }

  private async pollKsef(): Promise<void> {
    const invoice = this.invoice();
    const waitingForUpo = invoice?.ksef.status === KsefStatus.Accepted && !invoice.ksef.hasUpo;
    if (this.destroyed || !(this.ksefInProgress() || waitingForUpo)) {
      return;
    }

    await wait(KSEF_POLL_INTERVAL_MS);
    if (this.destroyed) {
      return;
    }

    try {
      this.invoice.set(await this.invoices.get(this.id()));
    } catch (error) {
      this.error.set(toProblemDetails(error).title);
      return;
    }
    await this.pollKsef();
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
        const what = issued.kind === InvoiceKind.Correction ? 'Correction' : 'Invoice';
        this.notifier.show(`${what} ${issued.number} issued.`);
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
        this.notifier.show('Draft deleted.');
        await this.router.navigateByUrl('/invoices');
      });
    }
  }

  /** Starts a correction (a draft with the invoice's current items) and opens it for editing. */
  protected async correct(): Promise<void> {
    await this.run(async () => {
      const correction = await this.invoices.createCorrection(this.id());
      await this.router.navigateByUrl(`/invoices/${correction.id}/correction`);
    });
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

  protected async markPaid(): Promise<void> {
    if (this.paymentForm.invalid) {
      this.paymentForm.markAllAsTouched();
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      this.invoice.set(
        await this.invoices.markPaid(this.id(), this.paymentForm.controls.paidOn.value),
      );
      this.notifier.show('Marked as paid.');
    } catch (error) {
      // A date in the future comes back as a field error and shows under the date.
      const [message] = applyServerErrors(this.paymentForm, toProblemDetails(error));
      this.error.set(message ?? null);
    } finally {
      this.busy.set(false);
    }
  }

  protected async markUnpaid(): Promise<void> {
    await this.run(async () => {
      this.invoice.set(await this.invoices.markUnpaid(this.id()));
      this.paymentForm.reset();
      this.notifier.show('Marked as unpaid.');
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
