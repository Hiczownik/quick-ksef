import { Decimal, divideRoundHalfUp, parseDecimal, toScale } from '../../shared/money/decimal';

/** A VAT rate as the API knows it (codes used on invoices and in KSeF), in summary order: highest first. */
export interface VatRate {
  readonly code: string;
  readonly label: string;
  readonly percent: bigint;
}

const rate = (code: string, label: string, percent: string): VatRate => ({
  code,
  label,
  percent: BigInt(percent),
});

export const EXEMPT_VAT_CODE = 'zw';

/** Same list and order as the backend's VatRate. */
export const VAT_RATES: readonly VatRate[] = [
  rate('23', '23%', '23'),
  rate('8', '8%', '8'),
  rate('5', '5%', '5'),
  rate('0', '0%', '0'),
  rate(EXEMPT_VAT_CODE, 'zw (exempt)', '0'),
  rate('np', 'np (outside Polish VAT)', '0'),
];

/** Decimal places the API accepts; more are a validation error, not rounded away. */
export const QUANTITY_DECIMALS = 6;
export const PRICE_DECIMALS = 2;
const PERCENT = 100n;
const ZERO = 0n;
/** 10^6: turns a quantity with 6 decimal places back into whole units. */
const QUANTITY_FACTOR = 10n ** BigInt(QUANTITY_DECIMALS);

export interface LineAmounts {
  readonly quantity: string;
  readonly unitNetPrice: string;
  readonly vatRate: string;
}

export interface RateTotal {
  readonly rate: VatRate;
  /** All amounts in grosze. */
  readonly net: bigint;
  readonly vat: bigint;
  readonly gross: bigint;
}

export interface InvoiceTotals {
  /** Net value per line in grosze; null while a line's quantity or price isn't a valid number yet. */
  readonly lineNets: readonly (bigint | null)[];
  readonly byRate: readonly RateTotal[];
  readonly net: bigint;
  readonly vat: bigint;
  readonly gross: bigint;
}

const withinScale = (value: Decimal | null, maxDecimals: number): value is Decimal =>
  !!value && value.scale <= maxDecimals;

/** Quantity × unit price, rounded half up to grosze. Null when either isn't a valid number. */
export function lineNet(line: LineAmounts): bigint | null {
  const quantity = parseDecimal(line.quantity);
  const price = parseDecimal(line.unitNetPrice);
  if (!withinScale(quantity, QUANTITY_DECIMALS) || !withinScale(price, PRICE_DECIMALS)) {
    return null;
  }
  // quantity has 6 decimals and price 2, so the product has 8; dividing by 10^6 leaves grosze.
  const product = toScale(quantity, QUANTITY_DECIMALS) * toScale(price, PRICE_DECIMALS);
  return divideRoundHalfUp(product, QUANTITY_FACTOR);
}

/**
 * The live preview of the invoice totals, calculated exactly like the backend:
 * VAT once per rate from the sum of net amounts (not per line), rounded half up.
 */
export function calculateTotals(lines: readonly LineAmounts[]): InvoiceTotals {
  const lineNets = lines.map(lineNet);

  const byRate = VAT_RATES.flatMap((vatRate): RateTotal[] => {
    const nets = lines
      .map((line, index) => (line.vatRate === vatRate.code ? lineNets[index] : null))
      .filter((net): net is bigint => net !== null);
    if (!nets.length) {
      return [];
    }
    const net = nets.reduce((sum, value) => sum + value, ZERO);
    const vat = divideRoundHalfUp(net * vatRate.percent, PERCENT);
    return [{ rate: vatRate, net, vat, gross: net + vat }];
  });

  const sum = (pick: (total: RateTotal) => bigint): bigint =>
    byRate.reduce((total, rateTotal) => total + pick(rateTotal), ZERO);

  return {
    lineNets,
    byRate,
    net: sum((t) => t.net),
    vat: sum((t) => t.vat),
    gross: sum((t) => t.gross),
  };
}
