import { FormControl } from '@angular/forms';
import { errorMessage } from './error-message';
import {
  bankAccountValidator,
  digitsOnly,
  formatBankAccount,
  randomTestNip,
  isValidBankAccount,
  isValidNip,
  nipValidator,
  postalCodeValidator,
} from './polish-validators';

// The same examples as the backend's NipTests and BankAccountNumberTests, so both sides agree.
describe('isValidNip', () => {
  it.each([
    '5260250274',
    '526-025-02-74',
    '526 025 02 74',
    'PL5260250274',
    ' pl 526-025-02-74 ',
    '7680002466',
  ])('accepts %s', (nip) => {
    expect(isValidNip(nip)).toBe(true);
  });

  it.each([
    '5260250275',
    '1234567890',
    '526025027',
    '52602502744',
    '52602502A4',
    'DE5260250274',
    '0702909538', // valid checksum, impossible tax office prefix (starts with 0)
    '1003000001', // valid checksum, impossible tax office prefix "100"
  ])('rejects %s', (nip) => {
    expect(isValidNip(nip)).toBe(false);
  });
});

describe('isValidBankAccount', () => {
  it.each([
    '61109010140000071219812874',
    '61 1090 1014 0000 0712 1981 2874',
    'PL61 1090 1014 0000 0712 1981 2874',
  ])('accepts %s', (account) => {
    expect(isValidBankAccount(account)).toBe(true);
  });

  it.each([
    '61109010140000071219812875',
    '6110901014000007121981287',
    'DE61109010140000071219812874',
  ])('rejects %s', (account) => {
    expect(isValidBankAccount(account)).toBe(false);
  });
});

describe('digitsOnly', () => {
  it('removes the PL prefix and separators', () => {
    expect(digitsOnly('PL 526-025-02-74')).toBe('5260250274');
  });
});

describe('validators on form controls', () => {
  it.each([
    { name: 'NIP', validator: nipValidator, invalid: '1234567890', message: 'not a valid NIP' },
    { name: 'postal code', validator: postalCodeValidator, invalid: '00850', message: '00-000' },
    {
      name: 'bank account',
      validator: bankAccountValidator,
      invalid: '123',
      message: 'account number',
    },
  ])(
    '$name: empty passes (required is separate), invalid gets a message',
    ({ validator, invalid, message }) => {
      const control = new FormControl('', validator);
      expect(control.valid).toBe(true);

      control.setValue(invalid);

      expect(errorMessage(control)).toContain(message);
    },
  );
});

describe('formatBankAccount', () => {
  it('groups the digits like a printed account number', () => {
    expect(formatBankAccount('61109010140000071219812874')).toBe(
      '61 1090 1014 0000 0712 1981 2874',
    );
  });
});

/** Enough draws to hit the "checksum is 10, draw again" path many times. */
const SAMPLE_SIZE = 200;

describe('randomTestNip', () => {
  it('always gives a valid NIP', () => {
    const nips = Array.from({ length: SAMPLE_SIZE }, () => randomTestNip());

    expect(nips.every(isValidNip)).toBe(true);
  });
});
