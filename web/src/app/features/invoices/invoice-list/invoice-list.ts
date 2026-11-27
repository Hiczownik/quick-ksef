import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  inject,
  OnInit,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { debounceTime, distinctUntilChanged } from 'rxjs';
import { toProblemDetails } from '../../../core/api/problem-details';
import { saveFile } from '../../../shared/download';
import { formatAmount } from '../../../shared/money/decimal';
import { Page } from '../../contractors/contractors.service';
import { InvoiceStatusBadge } from '../invoice-status';
import { InvoicesService, InvoiceStatus, InvoiceSummary, PaymentFilter } from '../invoices.service';
import { KSEF_LABELS, KSEF_TONES, KsefTone } from '../ksef-status';
import { PaymentStatusBadge } from '../payment-status';

const SEARCH_DEBOUNCE_MS = 300;
export const PAGE_SIZE = 20;

/** The status filter; "all" sends no status to the API. */
export const ALL_STATUSES = 'all';
type StatusFilter = InvoiceStatus | typeof ALL_STATUSES;

/** The payment filter; "any" sends none. Links (e.g. from the dashboard) set it with ?payment=Overdue. */
export const ANY_PAYMENT = 'any';
type PaymentChoice = PaymentFilter | typeof ANY_PAYMENT;
const PAYMENT_QUERY_PARAM = 'payment';

function isPaymentFilter(value: string | null): value is PaymentFilter {
  return Object.values<string | null>(PaymentFilter).includes(value);
}

/** Drafts first, then issued invoices from the newest number (the API's order). */
@Component({
  selector: 'app-invoice-list',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatButtonToggleModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatPaginatorModule,
    MatProgressBarModule,
    MatSelectModule,
    MatTableModule,
    MatTooltipModule,
    InvoiceStatusBadge,
    PaymentStatusBadge,
  ],
  templateUrl: './invoice-list.html',
  styleUrl: './invoice-list.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class InvoiceList implements OnInit {
  private readonly invoices = inject(InvoicesService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly route = inject(ActivatedRoute);

  protected readonly columns = [
    'number',
    'buyer',
    'issueDate',
    'dueDate',
    'gross',
    'payment',
    'ksef',
    'actions',
  ] as const;
  protected readonly pageSize = PAGE_SIZE;
  protected readonly formatAmount = formatAmount;
  protected readonly InvoiceStatus = InvoiceStatus;

  // Typed helpers: in a mat-table cell the row variable is untyped, so the lookups happen here.
  protected ksefLabel(invoice: InvoiceSummary): string {
    return KSEF_LABELS[invoice.ksefStatus];
  }

  protected ksefTone(invoice: InvoiceSummary): KsefTone {
    return KSEF_TONES[invoice.ksefStatus];
  }
  protected readonly ALL_STATUSES = ALL_STATUSES;
  protected readonly ANY_PAYMENT = ANY_PAYMENT;
  protected readonly PaymentFilter = PaymentFilter;

  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly status = new FormControl<StatusFilter>(ALL_STATUSES, { nonNullable: true });
  protected readonly payment = new FormControl<PaymentChoice>(ANY_PAYMENT, { nonNullable: true });
  protected readonly page = signal<Page<InvoiceSummary> | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  /** Id of the invoice whose PDF is being downloaded. */
  protected readonly downloading = signal<string | null>(null);

  private pageIndex = 0;
  private latestRequest = 0;

  ngOnInit(): void {
    const linked = this.route.snapshot.queryParamMap.get(PAYMENT_QUERY_PARAM);
    if (isPaymentFilter(linked)) {
      this.payment.setValue(linked, { emitEvent: false });
    }

    this.search.valueChanges
      .pipe(
        debounceTime(SEARCH_DEBOUNCE_MS),
        distinctUntilChanged(),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe(() => this.reload());
    this.status.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.reload());
    this.payment.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.reload());

    void this.load();
  }

  protected changePage(event: PageEvent): void {
    this.pageIndex = event.pageIndex;
    void this.load();
  }

  protected async downloadPdf(invoice: InvoiceSummary): Promise<void> {
    this.downloading.set(invoice.id);
    this.error.set(null);
    try {
      const file = await this.invoices.downloadPdf(invoice.id);
      saveFile(file.content, file.fileName);
    } catch (error) {
      this.error.set(toProblemDetails(error).title);
    } finally {
      this.downloading.set(null);
    }
  }

  private reload(): void {
    this.pageIndex = 0;
    void this.load();
  }

  private async load(): Promise<void> {
    const request = ++this.latestRequest;
    const status = this.status.value;
    const payment = this.payment.value;
    this.loading.set(true);
    this.error.set(null);
    try {
      const page = await this.invoices.list({
        status: status === ALL_STATUSES ? undefined : status,
        payment: payment === ANY_PAYMENT ? undefined : payment,
        search: this.search.value.trim(),
        page: this.pageIndex + 1,
        pageSize: PAGE_SIZE,
      });
      if (request === this.latestRequest) {
        this.page.set(page);
      }
    } catch (error) {
      if (request === this.latestRequest) {
        this.error.set(toProblemDetails(error).title);
      }
    } finally {
      if (request === this.latestRequest) {
        this.loading.set(false);
      }
    }
  }
}
