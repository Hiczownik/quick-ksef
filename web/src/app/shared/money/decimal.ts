/**
 * Exact decimal numbers for money, without floating point.
 *
 * JavaScript numbers are binary floating point: 1.005 is stored as 1.00499999…, so
 * Math.round(1.005 * 100) / 100 gives 1.00 instead of 1.01. The backend uses C# decimal, which is exact,
 * so a float-based preview could show a total that differs by a grosz from the invoice the API creates.
 * Here every amount is a whole number (BigInt) with a known number of decimal places.
 */
export interface Decimal {
  /** The digits without the decimal point: 12.50 → 1250n. */
  readonly units: bigint;
  /** How many of the digits are after the decimal point: 12.50 → 2. */
  readonly scale: number;
}

const TEN = 10n;
const TWO = 2n;
const ZERO = 0n;
/** Money is shown with grosze: two decimal places. */
const MONEY_DECIMALS = 2;

// Whitespace, including the (narrow) non-breaking spaces Polish formatting uses: "1 234,56" → "1234,56".
// https://regex101.com/?flavor=javascript&regex=%5Cs&flags=g&testString=1%20234%2C56%0A1234
const WHITESPACE = /\s/g;

// A non-negative decimal with "." or "," as the separator. Matches "1234", "0,5", "12.50"; rejects "-1", "1e3", "1,2,3", ",5".
// https://regex101.com/?flavor=javascript&regex=%5E%5Cd%2B(%3F%3A%5B.%2C%5D%5Cd%2B)%3F%24&flags=gm&testString=1234%0A0%2C5%0A12.50%0A-1%0A1e3%0A1%2C2%2C3%0A%2C5
const DECIMAL_TEXT = /^\d+(?:[.,]\d+)?$/;

/** Reads what a user typed. Polish users type "12,50", so both "," and "." are accepted. Null when it isn't a number. */
export function parseDecimal(text: string): Decimal | null {
  const compact = text.replace(WHITESPACE, '');
  if (!DECIMAL_TEXT.test(compact)) {
    return null;
  }
  const [whole = '', fraction = ''] = compact.replace(',', '.').split('.');
  return { units: BigInt(whole + fraction), scale: fraction.length };
}

/** a / b for non-negative numbers, rounded half up like the VAT act (and MidpointRounding.AwayFromZero). */
export function divideRoundHalfUp(dividend: bigint, divisor: bigint): bigint {
  return (dividend * TWO + divisor) / (TWO * divisor);
}

/** The value as a whole number with exactly `scale` decimal places, rounding half up if it has more. */
export function toScale(value: Decimal, scale: number): bigint {
  return value.scale <= scale
    ? value.units * TEN ** BigInt(scale - value.scale)
    : divideRoundHalfUp(value.units, TEN ** BigInt(value.scale - scale));
}

/** For the JSON body: "12,50" → 12.5. The text has few digits, so the number round-trips exactly to C# decimal. */
export function toNumber(value: Decimal): number {
  const digits = value.units.toString().padStart(value.scale + 1, '0');
  const whole = digits.slice(0, digits.length - value.scale);
  const fraction = digits.slice(digits.length - value.scale);
  return Number(fraction ? `${whole}.${fraction}` : whole);
}

const GROSZE_PER_ZLOTY = TEN ** BigInt(MONEY_DECIMALS);
/** Non-breaking space between thousands, so an amount never breaks across two lines. */
export const THOUSANDS_SEPARATOR = ' ';

// Positions between digit groups of three, counted from the right: "1234567" → "1 234 567"; "123" is unchanged.
// https://regex101.com/?flavor=javascript&regex=%5CB(%3F%3D(%5Cd%7B3%7D)%2B(%3F!%5Cd))&flags=g&testString=1234567%0A123
const THOUSANDS = /\B(?=(\d{3})+(?!\d))/g;

/**
 * Grosze as Polish money text: 184500n → "1 845,00", the same as on the PDF.
 * Built from the exact value, so it never shows a float rounding artifact.
 */
export function formatGrosze(grosze: bigint): string {
  const sign = grosze < ZERO ? '-' : '';
  const absolute = grosze < ZERO ? -grosze : grosze;
  const whole = (absolute / GROSZE_PER_ZLOTY).toString().replace(THOUSANDS, THOUSANDS_SEPARATOR);
  const fraction = (absolute % GROSZE_PER_ZLOTY).toString().padStart(MONEY_DECIMALS, '0');
  return `${sign}${whole},${fraction}`;
}

/**
 * An amount from the API (a JSON number like 1897.5) in the same format.
 * The API sends at most 2 decimal places, so rounding amount × 100 is exact here.
 */
export function formatAmount(amount: number): string {
  return formatGrosze(BigInt(Math.round(amount * Number(GROSZE_PER_ZLOTY))));
}

/** NBP publishes table A rates with 4 decimal places. */
const RATE_DECIMALS = 4;

/** An exchange rate in the Polish style NBP prints it: 4.4802 → "4,4802", 4.5 → "4,5000". */
export function formatRate(rate: number): string {
  return rate.toFixed(RATE_DECIMALS).replace('.', ',');
}

/** A number from the API back into form text, in the Polish style the user typed it: 1.5 → "1,5". */
export function toInputText(value: number): string {
  return String(value).replace('.', ',');
}

/** A quantity in the Polish style: 1.5 → "1,5". Same text the form shows when a draft is edited. */
export const formatQuantity = toInputText;
