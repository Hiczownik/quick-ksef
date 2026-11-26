import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';

/**
 * Client-side copies of the backend's value object rules (Nip, BankAccountNumber, Address).
 * They give instant feedback while typing; the API still validates everything and stays the source of truth.
 * Empty values pass: "required" is a separate validator.
 */

export const NIP_LENGTH = 10;
export const BANK_ACCOUNT_LENGTH = 26;

/** Official NIP checksum weights for digits 1–9, usually written as "6 5 7 2 3 4 5 6 7". */
const NIP_WEIGHTS: readonly number[] = Array.from('657234567', Number);
const NIP_CHECKSUM_MODULUS = 11;
const TAX_OFFICE_PREFIX_LENGTH = 3;
const COUNTRY_PREFIX = 'PL';
/** "PL" as IBAN digits (P = 25, L = 21), appended when checking an account number. */
const PL_IBAN_DIGITS = '2521';
const IBAN_MODULUS = 97n;
const IBAN_VALID_REMAINDER = 1n;
const CHECK_DIGITS_LENGTH = 2;

// Every character that is not a digit: "PL 526-025-02-74" → "5260250274" after removing them; "123" is unchanged.
// https://regex101.com/?flavor=javascript&regex=%5CD&flags=g&testString=PL%20526-025-02-74%0A123
const NON_DIGITS = /\D/g;

// Postal code "00-000": matches "00-850"; rejects "00850" and "0-850".
// https://regex101.com/?flavor=javascript&regex=%5E%5Cd%7B2%7D-%5Cd%7B3%7D%24&flags=gm&testString=00-850%0A00850%0A0-850
const POSTAL_CODE = /^\d{2}-\d{3}$/;

const withoutCountryPrefix = (value: string): string => {
  const trimmed = value.trim();
  return trimmed.toUpperCase().startsWith(COUNTRY_PREFIX)
    ? trimmed.slice(COUNTRY_PREFIX.length)
    : trimmed;
};

/** The digits of a NIP or account number as people type it: "PL 526-025-02-74" → "5260250274". */
export const digitsOnly = (value: string): string =>
  withoutCountryPrefix(value).replace(NON_DIGITS, '');

/** True when the text contains something other than digits, spaces, dashes and the PL prefix. */
const hasForeignCharacters = (value: string): boolean => {
  const separatorsRemoved = withoutCountryPrefix(value).replaceAll(' ', '').replaceAll('-', '');
  return separatorsRemoved.length !== digitsOnly(value).length;
};

/**
 * The first three digits are the tax office code: never starting with 0, never "x00".
 * Same rule as the backend's Nip and KSeF's FA(3) schema.
 */
const hasValidTaxOfficePrefix = (digits: string): boolean =>
  !digits.startsWith('0') && digits.slice(1, TAX_OFFICE_PREFIX_LENGTH) !== '00';

export function isValidNip(value: string): boolean {
  const digits = digitsOnly(value);
  if (
    digits.length !== NIP_LENGTH ||
    hasForeignCharacters(value) ||
    !hasValidTaxOfficePrefix(digits)
  ) {
    return false;
  }

  const sum = NIP_WEIGHTS.reduce(
    (total, weight, index) => total + weight * Number(digits[index]),
    0,
  );
  const checksum = sum % NIP_CHECKSUM_MODULUS;
  return checksum === Number(digits[NIP_LENGTH - 1]);
}

const DECIMAL_BASE = 10;
const CHECK_DIGITS = 1;
/** The first two digits are 1–9, so the tax office prefix never starts with 0 or ends in "00". */
const NONZERO_LEADING_DIGITS = 2;
const NONZERO_MIN = 1;

/**
 * A random valid NIP, for the shared KSeF TEST environment, where the documentation asks for random NIPs
 * instead of real companies. Only for testing: it may belong to a real business.
 */
export function randomTestNip(random: () => number = Math.random): string {
  const digit = (min: number): number => min + Math.floor(random() * (DECIMAL_BASE - min));
  const body = Array.from({ length: NIP_LENGTH - CHECK_DIGITS }, (_, index) =>
    digit(index < NONZERO_LEADING_DIGITS ? NONZERO_MIN : 0),
  );
  const checksum =
    NIP_WEIGHTS.reduce((total, weight, index) => total + weight * (body[index] ?? 0), 0) %
    NIP_CHECKSUM_MODULUS;
  // A remainder of 10 can't be a check digit, so such numbers are never NIPs: draw again (1 in 11 times).
  return checksum < DECIMAL_BASE ? [...body, checksum].join('') : randomTestNip(random);
}

/** IBAN mod-97 check for a Polish account: the 2 check digits move behind the number and "PL". */
export function isValidBankAccount(value: string): boolean {
  const digits = digitsOnly(value);
  if (digits.length !== BANK_ACCOUNT_LENGTH || hasForeignCharacters(value)) {
    return false;
  }

  const rearranged =
    digits.slice(CHECK_DIGITS_LENGTH) + PL_IBAN_DIGITS + digits.slice(0, CHECK_DIGITS_LENGTH);
  return BigInt(rearranged) % IBAN_MODULUS === IBAN_VALID_REMAINDER;
}

const textValidator =
  (errorKey: string, isValid: (value: string) => boolean): ValidatorFn =>
  (control: AbstractControl): ValidationErrors | null => {
    const value: unknown = control.value;
    if (typeof value !== 'string' || !value.trim()) {
      return null;
    }
    return isValid(value) ? null : { [errorKey]: true };
  };

export const PolishErrors = {
  nip: 'nip',
  postalCode: 'postalCode',
  bankAccount: 'bankAccount',
} as const;

export const nipValidator = textValidator(PolishErrors.nip, isValidNip);
export const postalCodeValidator = textValidator(PolishErrors.postalCode, (value) =>
  POSTAL_CODE.test(value.trim()),
);
export const bankAccountValidator = textValidator(PolishErrors.bankAccount, isValidBankAccount);

const ACCOUNT_CHECK_DIGITS = 2;
const ACCOUNT_GROUP_SIZE = 4;

/** The usual printed form of a Polish account number, as on the PDF: "61 1090 1014 0000 0712 1981 2874". */
export function formatBankAccount(account: string): string {
  const digits = digitsOnly(account);
  const groups = Array.from(
    { length: Math.ceil((digits.length - ACCOUNT_CHECK_DIGITS) / ACCOUNT_GROUP_SIZE) },
    (_, index) =>
      digits.slice(
        ACCOUNT_CHECK_DIGITS + index * ACCOUNT_GROUP_SIZE,
        ACCOUNT_CHECK_DIGITS + (index + 1) * ACCOUNT_GROUP_SIZE,
      ),
  );
  return [digits.slice(0, ACCOUNT_CHECK_DIGITS), ...groups].join(' ');
}
