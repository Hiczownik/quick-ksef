import {
  formatAmount,
  formatGrosze,
  parseDecimal,
  THOUSANDS_SEPARATOR,
  toNumber,
} from '../../shared/money/decimal';
import { calculateTotals, LineAmounts, lineNet } from './invoice-totals';

const line = (quantity: string, unitNetPrice: string, vatRate = '23'): LineAmounts => ({
  quantity,
  unitNetPrice,
  vatRate,
});

/** Formatted amount with a plain space instead of the non-breaking one, so expectations are easy to read. */
const money = (grosze: bigint | null): string | null =>
  grosze === null ? null : formatGrosze(grosze).replaceAll(THOUSANDS_SEPARATOR, ' ');

describe('parseDecimal and toNumber', () => {
  it.each([
    { text: '12,50', value: '12.5' },
    { text: '1 234.5', value: '1234.5' },
    { text: '0,005', value: '0.005' },
    { text: '7', value: '7' },
  ])('reads "$text" as $value', ({ text, value }) => {
    const parsed = parseDecimal(text);
    expect(parsed && toNumber(parsed)).toBe(Number(value));
  });

  it.each(['', '-1', '1e3', '1,2,3', ',5', 'abc'])('rejects "%s"', (text) => {
    expect(parseDecimal(text)).toBeNull();
  });
});

// The same cases as the backend's InvoiceTests, so the preview shows what the API will calculate.
describe('lineNet', () => {
  it.each([
    { quantity: '1,5', price: '33,33', net: '50,00' }, // 49.995 rounds half up
    { quantity: '1,005', price: '1', net: '1,01' }, // floating point would give 1.00
    { quantity: '10', price: '150', net: '1 500,00' },
  ])('$quantity × $price = $net', ({ quantity, price, net }) => {
    expect(money(lineNet(line(quantity, price)))).toBe(net);
  });

  it.each([
    { quantity: '', price: '10' },
    { quantity: '1', price: 'abc' },
    { quantity: '1', price: '1,005' }, // more than 2 decimals: invalid, not rounded
  ])(
    'is null while the line is incomplete or invalid ($quantity × $price)',
    ({ quantity, price }) => {
      expect(lineNet(line(quantity, price))).toBeNull();
    },
  );
});

describe('formatAmount', () => {
  it.each([
    { amount: '1897.5', text: '1 897,50' },
    { amount: '0.1', text: '0,10' },
    { amount: '1234567.89', text: '1 234 567,89' },
  ])('formats $amount as $text', ({ amount, text }) => {
    expect(formatAmount(Number(amount)).replaceAll(THOUSANDS_SEPARATOR, ' ')).toBe(text);
  });
});

describe('calculateTotals', () => {
  it('calculates VAT per rate from the sum of net amounts', () => {
    // Per line: 0.02 × 23% = 0.0046 → 0.00, three times 0.00. Per rate: 0.06 × 23% = 0.0138 → 0.01.
    const totals = calculateTotals([line('1', '0,02'), line('1', '0,02'), line('1', '0,02')]);

    expect(money(totals.vat)).toBe('0,01');
  });

  it('rounds half a grosz up, not to even', () => {
    // 0.50 × 5% = 0.025 → 0.03 (banker's rounding would give 0.02).
    expect(money(calculateTotals([line('1', '0,50', '5')]).vat)).toBe('0,03');
  });

  it('matches the backend integration test invoice', () => {
    const totals = calculateTotals([line('10', '150,00', '23'), line('1', '50,00', '5')]);

    expect(
      totals.byRate.map((t) => [t.rate.code, money(t.net), money(t.vat), money(t.gross)]),
    ).toEqual([
      ['23', '1 500,00', '345,00', '1 845,00'],
      ['5', '50,00', '2,50', '52,50'],
    ]);
    expect(money(totals.gross)).toBe('1 897,50');
  });

  it('orders rates from the highest and skips incomplete lines', () => {
    const totals = calculateTotals([
      line('1', '100', 'np'),
      line('1', '100', '8'),
      line('', '', '23'),
    ]);

    expect(totals.byRate.map((t) => t.rate.code)).toEqual(['8', 'np']);
    expect(totals.lineNets[2]).toBeNull();
    expect(money(totals.gross)).toBe('208,00');
  });
});
