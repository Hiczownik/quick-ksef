/** The app's home currency: amounts in it need no conversion. */
export const PLN = 'PLN';

/**
 * The currencies an invoice can be in: PLN and those of NBP table A, which have a daily average rate to convert
 * the VAT into PLN (the API checks the same list). The usual ones first, then the rest alphabetically.
 */
export const CURRENCIES: readonly string[] = [
  PLN,
  'EUR',
  'USD',
  'GBP',
  'CHF',
  'CZK',
  'AUD',
  'BRL',
  'CAD',
  'CLP',
  'CNY',
  'DKK',
  'HKD',
  'HUF',
  'IDR',
  'ILS',
  'INR',
  'ISK',
  'JPY',
  'KRW',
  'MXN',
  'MYR',
  'NOK',
  'NZD',
  'PHP',
  'RON',
  'SEK',
  'SGD',
  'THB',
  'TRY',
  'UAH',
  'ZAR',
];
