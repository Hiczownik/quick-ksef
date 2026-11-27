import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  OnInit,
  signal,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormArray, NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { Notifier } from '../../../shared/notifier';
import { Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { applyServerErrors, toProblemDetails } from '../../../core/api/problem-details';
import { addDays, todayInPoland } from '../../../shared/dates';
import { errorMessage } from '../../../shared/forms/error-message';
import { formatGrosze } from '../../../shared/money/decimal';
import { Company, CompanyService } from '../../company/company.service';
import { Contractor, ContractorsService } from '../../contractors/contractors.service';
import { CURRENCIES, PLN } from '../currencies';
import { calculateTotals, EXEMPT_VAT_CODE } from '../invoice-totals';
import {
  createLineGroup,
  EMPTY_LINE,
  InvoiceLinesEditor,
  LineGroup,
  LineValue,
  toLineValue,
  toSaveLine,
} from '../invoice-lines/invoice-lines';
import {
  Invoice,
  InvoicesService,
  InvoiceStatus,
  PaymentMethod,
  SaveInvoiceRequest,
} from '../invoices.service';

/** Same limit as the backend's InvoiceContent. */
const EXEMPTION_BASIS_MAX_LENGTH = 256;

const DEFAULT_PAYMENT_DAYS = 14;
/** The API's largest page: the contractor dropdown shows up to this many. */
const MAX_CONTRACTORS = 100;

/** Shown instead of the form when it can't be used. */
interface Blocker {
  readonly message: string;
  readonly link: string;
  readonly linkText: string;
}

/** Create a draft (invoices/new) or edit one (invoices/:id/edit). Totals are recalculated as the user types. */
@Component({
  selector: 'app-invoice-form',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatButtonToggleModule,
    MatCardModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatProgressBarModule,
    MatSelectModule,
    InvoiceLinesEditor,
  ],
  templateUrl: './invoice-form.html',
  styleUrl: './invoice-form.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class InvoiceForm implements OnInit {
  private readonly invoices = inject(InvoicesService);
  private readonly contractorsApi = inject(ContractorsService);
  private readonly companies = inject(CompanyService);
  private readonly router = inject(Router);
  private readonly notifier = inject(Notifier);
  private readonly fb = inject(NonNullableFormBuilder);

  /** From the route (invoices/:id/edit); undefined on invoices/new. */
  readonly id = input<string>();

  protected readonly errorMessage = errorMessage;
  protected readonly formatGrosze = formatGrosze;
  protected readonly PaymentMethod = PaymentMethod;
  protected readonly currencies = CURRENCIES;
  protected readonly PLN = PLN;

  protected readonly loading = signal(true);
  protected readonly saving = signal(false);
  protected readonly errors = signal<readonly string[]>([]);
  protected readonly blocker = signal<Blocker | null>(null);
  protected readonly contractors = signal<readonly Contractor[]>([]);
  private readonly company = signal<Company | null>(null);

  protected readonly form = this.fb.group({
    contractorId: ['', Validators.required],
    saleDate: [todayInPoland(), Validators.required],
    dueDate: [addDays(todayInPoland(), DEFAULT_PAYMENT_DAYS), Validators.required],
    paymentMethod: this.fb.control<PaymentMethod>(PaymentMethod.Transfer),
    currency: [PLN],
    vatExemptionBasis: ['', Validators.maxLength(EXEMPTION_BASIS_MAX_LENGTH)],
    lines: new FormArray<LineGroup>([]),
  });

  /** The form's value as a signal, so the totals below recalculate on every keystroke. */
  private readonly value = toSignal(
    this.form.valueChanges.pipe(map(() => this.form.getRawValue())),
    { initialValue: this.form.getRawValue() },
  );

  protected readonly totals = computed(() => calculateTotals(this.value().lines));
  protected readonly hasExemptLine = computed(() =>
    this.value().lines.some((line) => line.vatRate === EXEMPT_VAT_CODE),
  );
  /** The API rejects "transfer" without a bank account to print on the invoice. */
  protected readonly canPayByTransfer = computed(() => !!this.company()?.bankAccount);

  constructor() {
    this.addLine();

    // The legal basis is required only when a line is VAT-exempt ("zw"), like on the server.
    effect(() => {
      const basis = this.form.controls.vatExemptionBasis;
      if (this.hasExemptLine()) {
        basis.addValidators(Validators.required);
      } else {
        basis.removeValidators(Validators.required);
      }
      basis.updateValueAndValidity({ emitEvent: false });
    });
  }

  protected get lines(): FormArray<LineGroup> {
    return this.form.controls.lines;
  }

  async ngOnInit(): Promise<void> {
    try {
      const [company, contractorPage] = await Promise.all([
        this.companies.get(),
        this.contractorsApi.list({ page: 1, pageSize: MAX_CONTRACTORS }),
      ]);
      this.company.set(company);
      this.contractors.set(contractorPage.items);

      if (!company) {
        this.blocker.set({
          message:
            'Set up your company profile first: it is printed as the seller on every invoice.',
          link: '/company',
          linkText: 'Go to company profile',
        });
        return;
      }
      if (!company.bankAccount) {
        this.form.controls.paymentMethod.setValue(PaymentMethod.Cash);
      }

      const id = this.id();
      if (id) {
        this.showDraft(await this.invoices.get(id), contractorPage.items);
      }
    } catch (error) {
      this.errors.set([toProblemDetails(error).title]);
    } finally {
      this.loading.set(false);
    }
  }

  private addLine(line: LineValue = EMPTY_LINE): void {
    this.lines.push(createLineGroup(line));
  }

  protected async save(): Promise<void> {
    if (this.form.invalid || this.saving()) {
      this.form.markAllAsTouched();
      return;
    }

    this.saving.set(true);
    this.errors.set([]);
    const id = this.id();
    try {
      const request = this.toRequest();
      const saved = id
        ? await this.invoices.update(id, request)
        : await this.invoices.create(request);
      this.notifier.show('Draft saved.');
      await this.router.navigateByUrl(`/invoices/${saved.id}`);
    } catch (error) {
      this.errors.set(applyServerErrors(this.form, toProblemDetails(error)));
    } finally {
      this.saving.set(false);
    }
  }

  private toRequest(): SaveInvoiceRequest {
    const value = this.form.getRawValue();
    return {
      contractorId: value.contractorId,
      saleDate: value.saleDate,
      dueDate: value.dueDate,
      paymentMethod: value.paymentMethod,
      vatExemptionBasis: this.hasExemptLine() ? value.vatExemptionBasis.trim() || null : null,
      lines: value.lines.map(toSaveLine),
      currency: value.currency,
    };
  }

  /**
   * Fills the form from a saved draft. The invoice keeps a copy of the buyer, not a link, so the contractor
   * is found again by NIP (unique in each user's list).
   */
  private showDraft(invoice: Invoice, contractors: readonly Contractor[]): void {
    if (invoice.status !== InvoiceStatus.Draft) {
      this.blocker.set({
        message: `Invoice ${invoice.number} is issued and can't be changed. Mistakes are fixed with a correction invoice.`,
        link: `/invoices/${invoice.id}`,
        linkText: 'Back to the invoice',
      });
      return;
    }

    const contractor = contractors.find((c) => c.nip === invoice.buyer.nip);
    this.lines.clear();
    [...invoice.lines]
      .sort((a, b) => a.position - b.position)
      .forEach((line) => this.addLine(toLineValue(line)));
    this.form.patchValue({
      contractorId: contractor?.id ?? '',
      saleDate: invoice.saleDate,
      dueDate: invoice.dueDate,
      paymentMethod: invoice.paymentMethod,
      vatExemptionBasis: invoice.vatExemptionBasis ?? '',
      currency: invoice.currency,
    });

    if (!contractor) {
      this.errors.set([
        `${invoice.buyer.name} is no longer in your contractors. Choose the buyer again.`,
      ]);
    }
  }
}
