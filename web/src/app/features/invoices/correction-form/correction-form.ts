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
import { FormArray, FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { applyServerErrors, toProblemDetails } from '../../../core/api/problem-details';
import { errorMessage } from '../../../shared/forms/error-message';
import { formatGrosze } from '../../../shared/money/decimal';
import { Notifier } from '../../../shared/notifier';
import { calculateTotals, EXEMPT_VAT_CODE } from '../invoice-totals';
import {
  createLineGroup,
  InvoiceLinesEditor,
  LineGroup,
  toLineValue,
  toSaveLine,
} from '../invoice-lines/invoice-lines';
import { LinesTable } from '../invoice-lines/lines-table';
import { Invoice, InvoiceKind, InvoicesService, InvoiceStatus } from '../invoices.service';

/** Same limits as the backend's Invoice and InvoiceContent. */
const REASON_MAX_LENGTH = 256;
const EXEMPTION_BASIS_MAX_LENGTH = 256;
const GROSZE_PER_ZLOTY = 100;
const NO_LINES = 0;
const ZERO = 0n;

/** An amount from the API (at most 2 decimal places) in grosze, to subtract exactly from the live totals. */
const toGrosze = (amount: number): bigint => BigInt(Math.round(amount * GROSZE_PER_ZLOTY));

interface Amounts {
  readonly net: bigint;
  readonly vat: bigint;
  readonly gross: bigint;
}

/**
 * Edits a draft correction (invoices/:id/correction): its reason and the items after it. The items before are
 * fixed, so the page shows them and, as the user types, how the totals change.
 */
@Component({
  selector: 'app-correction-form',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatProgressBarModule,
    InvoiceLinesEditor,
    LinesTable,
  ],
  templateUrl: './correction-form.html',
  styleUrl: './correction-form.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CorrectionForm implements OnInit {
  private readonly invoices = inject(InvoicesService);
  private readonly router = inject(Router);
  private readonly notifier = inject(Notifier);

  /** From the route: invoices/:id/correction. */
  readonly id = input.required<string>();

  protected readonly errorMessage = errorMessage;
  protected readonly formatGrosze = formatGrosze;
  protected readonly noLines = NO_LINES;

  protected readonly correction = signal<Invoice | null>(null);
  protected readonly loading = signal(true);
  protected readonly saving = signal(false);
  protected readonly errors = signal<readonly string[]>([]);
  /** Shown instead of the form when this isn't a draft correction. */
  protected readonly blocker = signal<string | null>(null);

  protected readonly form = new FormGroup({
    correctionReason: new FormControl('', {
      nonNullable: true,
      validators: Validators.maxLength(REASON_MAX_LENGTH),
    }),
    vatExemptionBasis: new FormControl('', {
      nonNullable: true,
      validators: Validators.maxLength(EXEMPTION_BASIS_MAX_LENGTH),
    }),
    lines: new FormArray<LineGroup>([]),
  });

  private readonly value = toSignal(
    this.form.valueChanges.pipe(map(() => this.form.getRawValue())),
    { initialValue: this.form.getRawValue() },
  );

  protected readonly after = computed(() => calculateTotals(this.value().lines));
  protected readonly before = computed((): Amounts => {
    const summary = this.correction()?.correction?.summaryBefore ?? [];
    return {
      net: summary.reduce((sum, total) => sum + toGrosze(total.net), ZERO),
      vat: summary.reduce((sum, total) => sum + toGrosze(total.vat), ZERO),
      gross: summary.reduce((sum, total) => sum + toGrosze(total.gross), ZERO),
    };
  });
  protected readonly difference = computed((): Amounts => ({
    net: this.after().net - this.before().net,
    vat: this.after().vat - this.before().vat,
    gross: this.after().gross - this.before().gross,
  }));
  protected readonly hasExemptLine = computed(
    () =>
      this.value().lines.some((line) => line.vatRate === EXEMPT_VAT_CODE) ||
      (this.correction()?.correction?.linesBefore ?? []).some(
        (line) => line.vatRate === EXEMPT_VAT_CODE,
      ),
  );

  constructor() {
    // The legal basis is required only when an item is VAT-exempt ("zw"), like on the server.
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
      const invoice = await this.invoices.get(this.id());
      if (invoice.kind !== InvoiceKind.Correction || invoice.status !== InvoiceStatus.Draft) {
        this.blocker.set(
          invoice.kind === InvoiceKind.Correction
            ? `Correction ${invoice.number} is issued and can't be changed.`
            : 'This is not a correction.',
        );
        return;
      }
      this.correction.set(invoice);
      [...invoice.lines]
        .sort((a, b) => a.position - b.position)
        .forEach((line) => this.lines.push(createLineGroup(toLineValue(line))));
      this.form.patchValue({
        correctionReason: invoice.correction?.reason ?? '',
        vatExemptionBasis: invoice.vatExemptionBasis ?? '',
      });
    } catch (error) {
      this.errors.set([toProblemDetails(error).title]);
    } finally {
      this.loading.set(false);
    }
  }

  protected async save(): Promise<void> {
    if (this.form.invalid || this.saving()) {
      this.form.markAllAsTouched();
      return;
    }

    this.saving.set(true);
    this.errors.set([]);
    const value = this.form.getRawValue();
    try {
      await this.invoices.updateCorrection(this.id(), {
        correctionReason: value.correctionReason.trim() || null,
        vatExemptionBasis: this.hasExemptLine() ? value.vatExemptionBasis.trim() || null : null,
        lines: value.lines.map(toSaveLine),
      });
      this.notifier.show('Correction saved.');
      await this.router.navigateByUrl(`/invoices/${this.id()}`);
    } catch (error) {
      this.errors.set(applyServerErrors(this.form, toProblemDetails(error)));
    } finally {
      this.saving.set(false);
    }
  }

  /** "To refund" when the amount goes down, "To pay" when it goes up. */
  protected differenceLabel(): string {
    const gross = this.difference().gross;
    if (gross === ZERO) {
      return 'No change yet';
    }
    return gross < ZERO
      ? `To refund: ${formatGrosze(-gross)} PLN`
      : `To pay: ${formatGrosze(gross)} PLN`;
  }
}
