import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { textOf } from '../../../testing/form-helpers';
import { formatAmount } from '../../shared/money/decimal';
import { Dashboard } from './dashboard';
import { Dashboard as DashboardData, DashboardService, MonthlyRevenue } from './dashboard.service';

const MONTHS_SHOWN = 12;
const MONTH_DIGITS = 2;
const NOVEMBER_NET = 3000;
const NOVEMBER_GROSS = 3690;
const NOVEMBER_INVOICES = 2;
const UNPAID_COUNT = 3;
const UNPAID_GROSS = 3198;
const OVERDUE_COUNT = 6;
const OVERDUE_GROSS = 2583;
const DAYS_OVERDUE = 41;
const NOT_IN_KSEF = 4;

const emptyMonths = (): MonthlyRevenue[] =>
  Array.from({ length: MONTHS_SHOWN }, (_, index) => ({
    month: `2026-${String(index + 1).padStart(MONTH_DIGITS, '0')}-01`,
    net: 0,
    gross: 0,
    invoiceCount: 0,
  }));

const EMPTY: DashboardData = {
  currency: 'PLN',
  today: '2026-12-15',
  months: emptyMonths(),
  unpaid: { count: 0, gross: 0 },
  overdue: { count: 0, gross: 0 },
  mostOverdue: [],
  notInKsef: 0,
  drafts: 0,
};

const BUSY: DashboardData = {
  ...EMPTY,
  months: [
    ...emptyMonths().slice(0, -1),
    {
      month: '2026-12-01',
      net: NOVEMBER_NET,
      gross: NOVEMBER_GROSS,
      invoiceCount: NOVEMBER_INVOICES,
    },
  ],
  unpaid: { count: UNPAID_COUNT, gross: UNPAID_GROSS },
  overdue: { count: OVERDUE_COUNT, gross: OVERDUE_GROSS },
  mostOverdue: [
    {
      id: 'overdue-id',
      number: 'FV/2026/10/002',
      buyerName: 'Nowak Sp. z o.o.',
      dueDate: '2026-11-04',
      daysOverdue: DAYS_OVERDUE,
      gross: OVERDUE_GROSS,
    },
  ],
  notInKsef: NOT_IN_KSEF,
};

describe('Dashboard', () => {
  let fixture: ComponentFixture<Dashboard>;
  const dashboards = { get: vi.fn<() => Promise<DashboardData>>() };

  beforeEach(() => {
    dashboards.get.mockReset();
    TestBed.configureTestingModule({
      imports: [Dashboard],
      providers: [provideRouter([]), { provide: DashboardService, useValue: dashboards }],
    });
  });

  async function render(): Promise<HTMLElement> {
    fixture = TestBed.createComponent(Dashboard);
    await fixture.whenStable();
    return fixture.nativeElement as HTMLElement;
  }

  const tile = (element: HTMLElement, id: string): HTMLElement | null =>
    element.querySelector<HTMLElement>(`[aria-labelledby="${id}"]`);

  it('shows a new user the first steps instead of zeros', async () => {
    dashboards.get.mockResolvedValue(EMPTY);

    const element = await render();

    expect(element.querySelector('.first-steps')?.textContent).toContain('Three steps');
    expect(element.querySelector('.tiles')).toBeNull();
  });

  it("shows this month's sales and the money still to come in", async () => {
    dashboards.get.mockResolvedValue(BUSY);

    const element = await render();

    expect(tile(element, 'tile-month')?.textContent).toContain(`${formatAmount(NOVEMBER_NET)} PLN`);
    expect(tile(element, 'tile-month')?.textContent).toContain('2 invoices');
    expect(tile(element, 'tile-unpaid')?.textContent).toContain(
      `${formatAmount(UNPAID_GROSS)} PLN`,
    );
    expect(tile(element, 'tile-ksef')?.textContent).toContain(String(NOT_IN_KSEF));
  });

  it('links the unpaid and overdue tiles to the filtered invoice list', async () => {
    dashboards.get.mockResolvedValue(BUSY);

    const element = await render();

    expect(tile(element, 'tile-unpaid')?.getAttribute('href')).toBe('/invoices?payment=Unpaid');
    const overdue = tile(element, 'tile-overdue');
    expect(overdue?.getAttribute('href')).toBe('/invoices?payment=Overdue');
    // The error color never comes alone: the warning icon and the label go with it.
    expect(overdue?.classList).toContain('alert');
    expect(overdue?.querySelector('mat-icon')?.textContent).toBe('warning');
  });

  it('lists the longest overdue invoices and links to all of them', async () => {
    dashboards.get.mockResolvedValue(BUSY);

    const element = await render();

    expect(textOf(fixture, '.overdue tbody tr')).toContain('FV/2026/10/002');
    expect(textOf(fixture, '.overdue tbody tr')).toContain(`${DAYS_OVERDUE} days`);
    expect(element.querySelector('.see-all')?.textContent).toContain('See all 6 overdue invoices');
  });

  it('says when nothing is overdue', async () => {
    dashboards.get.mockResolvedValue({ ...BUSY, overdue: { count: 0, gross: 0 }, mostOverdue: [] });

    const element = await render();

    expect(textOf(fixture, '.nothing')).toBe('Nothing overdue.');
    expect(tile(element, 'tile-overdue')?.classList).not.toContain('alert');
  });

  it('shows why the numbers could not be loaded', async () => {
    dashboards.get.mockRejectedValue(
      new HttpErrorResponse({
        status: HttpStatusCode.ServiceUnavailable,
        error: { title: 'The database is waking up. Try again in a minute.' },
      }),
    );

    await render();

    expect(textOf(fixture, '[role=alert]')).toContain('waking up');
  });
});
