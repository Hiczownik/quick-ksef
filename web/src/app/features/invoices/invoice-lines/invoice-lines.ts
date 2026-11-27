import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { FormArray, FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatTooltipModule } from '@angular/material/tooltip';
import { decimalValidator } from '../../../shared/forms/decimal-validators';
import { errorMessage } from '../../../shared/forms/error-message';
import { formatGrosze, parseDecimal, toInputText, toNumber } from '../../../shared/money/decimal';
import { PRICE_DECIMALS, QUANTITY_DECIMALS, VAT_RATES } from '../invoice-totals';
import { InvoiceLine, SaveInvoiceLine } from '../invoices.service';

/** Same limits as the backend's InvoiceLine and InvoiceContent. */
const LINE_NAME_MAX_LENGTH = 256;
const UNIT_MAX_LENGTH = 20;
export const MAX_LINES = 100;

const DEFAULT_UNIT = 'szt.';
const DEFAULT_VAT_RATE = '23';

/** One item as the user types it: numbers stay text until they're valid, in the Polish style ("1,5"). */
export interface LineValue {
  readonly name: string;
  readonly quantity: string;
  readonly unit: string;
  readonly unitNetPrice: string;
  readonly vatRate: string;
}

export type LineGroup = FormGroup<{ [Key in keyof LineValue]: FormControl<string> }>;

export const EMPTY_LINE: LineValue = {
  name: '',
  quantity: '1',
  unit: DEFAULT_UNIT,
  unitNetPrice: '',
  vatRate: DEFAULT_VAT_RATE,
};

/** The form controls of one item, with the same rules as the API. */
export function createLineGroup(line: LineValue = EMPTY_LINE): LineGroup {
  return new FormGroup({
    name: new FormControl(line.name, {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(LINE_NAME_MAX_LENGTH)],
    }),
    quantity: new FormControl(line.quantity, {
      nonNullable: true,
      validators: [
        Validators.required,
        decimalValidator({ maxDecimals: QUANTITY_DECIMALS, positive: true }),
      ],
    }),
    unit: new FormControl(line.unit, {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(UNIT_MAX_LENGTH)],
    }),
    unitNetPrice: new FormControl(line.unitNetPrice, {
      nonNullable: true,
      validators: [
        Validators.required,
        decimalValidator({ maxDecimals: PRICE_DECIMALS, positive: false }),
      ],
    }),
    vatRate: new FormControl(line.vatRate, { nonNullable: true, validators: Validators.required }),
  });
}

/** A saved line back into form text. */
export const toLineValue = (line: InvoiceLine): LineValue => ({
  name: line.name,
  quantity: toInputText(line.quantity),
  unit: line.unit,
  unitNetPrice: toInputText(line.unitNetPrice),
  vatRate: line.vatRate,
});

/** The validators guarantee a number; this only turns the checked text into one. */
function numberFrom(text: string): number {
  const parsed = parseDecimal(text);
  if (!parsed) {
    throw new Error(`"${text}" passed validation but is not a number.`);
  }
  return toNumber(parsed);
}

export const toSaveLine = (line: LineValue): SaveInvoiceLine => ({
  name: line.name.trim(),
  quantity: numberFrom(line.quantity),
  unit: line.unit.trim(),
  unitNetPrice: numberFrom(line.unitNetPrice),
  vatRate: line.vatRate,
});

/**
 * The items of an invoice or a correction: one row per item, with its live net value, and add/remove buttons.
 * The parent owns the FormArray (it saves it) and calculates the totals; this only edits the rows.
 */
@Component({
  selector: 'app-invoice-lines',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatSelectModule,
    MatTooltipModule,
  ],
  templateUrl: './invoice-lines.html',
  styleUrl: './invoice-lines.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class InvoiceLinesEditor {
  readonly lines = input.required<FormArray<LineGroup>>();
  /** Net value of each row in grosze, null while its numbers aren't valid yet. */
  readonly nets = input.required<readonly (bigint | null)[]>();
  /** An invoice needs at least one item; a correction can remove them all (it cancels the invoice). */
  readonly minLines = input(1);

  protected readonly errorMessage = errorMessage;
  protected readonly vatRates = VAT_RATES;
  protected readonly maxLines = MAX_LINES;

  protected addLine(): void {
    if (this.lines().length < MAX_LINES) {
      this.lines().push(createLineGroup());
    }
  }

  protected removeLine(index: number): void {
    if (this.lines().length > this.minLines()) {
      this.lines().removeAt(index);
    }
  }

  /** The live net value of a row, or a dash while its quantity or price isn't a valid number yet. */
  protected netText(index: number): string {
    const net = this.nets()[index];
    return net === null || net === undefined ? '—' : formatGrosze(net);
  }
}
