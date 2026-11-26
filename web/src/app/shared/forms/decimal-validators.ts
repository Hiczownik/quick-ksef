import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';
import { parseDecimal } from '../money/decimal';

export const DecimalErrors = {
  notNumber: 'decimal',
  tooManyDecimals: 'decimalPlaces',
  notPositive: 'positive',
} as const;

export interface DecimalRules {
  readonly maxDecimals: number;
  /** Quantity must be more than 0; a price of 0 is allowed (e.g. a free item). */
  readonly positive: boolean;
}

/** A non-negative decimal typed with "," or "." (see parseDecimal). Empty passes: "required" is separate. */
export function decimalValidator(rules: DecimalRules): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null => {
    const value: unknown = control.value;
    if (typeof value !== 'string' || !value.trim()) {
      return null;
    }

    const parsed = parseDecimal(value);
    if (!parsed) {
      return { [DecimalErrors.notNumber]: true };
    }
    if (parsed.scale > rules.maxDecimals) {
      return { [DecimalErrors.tooManyDecimals]: { max: rules.maxDecimals } };
    }
    if (rules.positive && !parsed.units) {
      return { [DecimalErrors.notPositive]: true };
    }
    return null;
  };
}
