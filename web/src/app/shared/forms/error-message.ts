import { AbstractControl, ValidationErrors } from '@angular/forms';
import { SERVER_ERROR } from '../../core/api/problem-details';
import { PolishErrors } from './polish-validators';

type MessageFactory = (error: unknown) => string;

const lengthFrom = (error: unknown): string =>
  typeof error === 'object' && error !== null && 'requiredLength' in error
    ? String(error.requiredLength)
    : '';

/**
 * One place for validation texts, so every form says the same thing for the same problem.
 * Order matters: the first error found is the one shown.
 */
const MESSAGES: ReadonlyArray<readonly [key: string, message: MessageFactory]> = [
  [SERVER_ERROR, (error) => String(error)],
  ['required', () => 'This field is required.'],
  ['email', () => 'Enter a valid email.'],
  ['minlength', (error) => `Use at least ${lengthFrom(error)} characters.`],
  ['maxlength', (error) => `Use at most ${lengthFrom(error)} characters.`],
  [PolishErrors.nip, () => 'This is not a valid NIP (10 digits with a correct checksum).'],
  [PolishErrors.postalCode, () => 'Use the format 00-000.'],
  [PolishErrors.bankAccount, () => 'This is not a valid Polish account number (26 digits).'],
];

/** The message for the control's first error, or an empty string when it's valid. */
export function errorMessage(control: AbstractControl): string {
  const errors: ValidationErrors | null = control.errors;
  if (!errors) {
    return '';
  }
  const found = MESSAGES.find(([key]) => key in errors);
  return found ? found[1](errors[found[0]]) : 'This value is not valid.';
}
