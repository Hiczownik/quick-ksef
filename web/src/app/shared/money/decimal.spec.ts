import { formatRate } from './decimal';

describe('formatRate', () => {
  it.each([
    { rate: '4.4802', text: '4,4802' },
    { rate: '4.5', text: '4,5000' }, // NBP always prints four decimal places
    { rate: '0.0265', text: '0,0265' }, // e.g. JPY
  ])('$rate → $text', ({ rate, text }) => {
    expect(formatRate(Number(rate))).toBe(text);
  });
});
