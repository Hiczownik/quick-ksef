import { ComponentFixture, TestBed } from '@angular/core/testing';
import { formatAmount } from '../../shared/money/decimal';
import { MonthlyRevenue } from './dashboard.service';
import { RevenueChart } from './revenue-chart';

const HIGH = 4000;
const HALF = 2000;
const GROSS_HIGH = 4920;
const GROSS_HALF = 2460;
const FULL_HEIGHT = '100%';
const HALF_HEIGHT = '50%';
const NO_HEIGHT = '0%';
const FEBRUARY_INVOICES = 3;

const MONTHS: MonthlyRevenue[] = [
  { month: '2025-12-01', net: HALF, gross: GROSS_HALF, invoiceCount: 1 },
  { month: '2026-01-01', net: 0, gross: 0, invoiceCount: 0 },
  { month: '2026-02-01', net: HIGH, gross: GROSS_HIGH, invoiceCount: FEBRUARY_INVOICES },
];

describe('RevenueChart', () => {
  let fixture: ComponentFixture<RevenueChart>;

  async function render(months: MonthlyRevenue[]): Promise<HTMLElement> {
    fixture = TestBed.createComponent(RevenueChart);
    fixture.componentRef.setInput('months', months);
    fixture.componentRef.setInput('currency', 'PLN');
    await fixture.whenStable();
    return fixture.nativeElement as HTMLElement;
  }

  const heights = (element: HTMLElement): string[] =>
    Array.from(element.querySelectorAll<HTMLElement>('.bar'), (bar) => bar.style.height);

  it('draws each month relative to the highest one', async () => {
    const element = await render(MONTHS);

    expect(heights(element)).toEqual([HALF_HEIGHT, NO_HEIGHT, FULL_HEIGHT]);
    expect(element.querySelector('.scale-value')?.textContent).toBe(`${formatAmount(HIGH)} PLN`);
  });

  it('draws a year without sales as empty, without dividing by zero', async () => {
    const element = await render(MONTHS.map((month) => ({ ...month, net: 0 })));

    expect(heights(element)).toEqual([NO_HEIGHT, NO_HEIGHT, NO_HEIGHT]);
  });

  it('names every column with its numbers, for screen readers and keyboard users', async () => {
    const element = await render(MONTHS);

    const labels = Array.from(element.querySelectorAll('.column'), (column) =>
      column.getAttribute('aria-label'),
    );
    expect(labels[0]).toBe(
      `December 2025: ${formatAmount(HALF)} PLN net, ${formatAmount(GROSS_HALF)} PLN gross, 1 invoice`,
    );
    expect(labels[2]).toBe(
      `February 2026: ${formatAmount(HIGH)} PLN net, ${formatAmount(GROSS_HIGH)} PLN gross, 3 invoices`,
    );
  });

  it('shows the year under the first month and under January', async () => {
    const element = await render(MONTHS);

    const years = Array.from(
      element.querySelectorAll('.month'),
      (month) => month.querySelector('.year')?.textContent ?? null,
    );
    expect(years).toEqual(['2025', '2026', null]);
  });

  it('has the same numbers in a table', async () => {
    const element = await render(MONTHS);

    const rows = Array.from(element.querySelectorAll('.table-view tbody tr'), (row) =>
      Array.from(row.querySelectorAll('th, td'), (cell) => cell.textContent?.trim()),
    );
    expect(rows).toEqual([
      ['December 2025', formatAmount(HALF), formatAmount(GROSS_HALF), '1'],
      ['January 2026', formatAmount(0), formatAmount(0), '0'],
      ['February 2026', formatAmount(HIGH), formatAmount(GROSS_HIGH), String(FEBRUARY_INVOICES)],
    ]);
  });
});
