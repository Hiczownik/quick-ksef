import { TestBed } from '@angular/core/testing';
import { MatSelectHarness } from '@angular/material/select/testing';
import { TestbedHarnessEnvironment } from '@angular/cdk/testing/testbed';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { Page } from '../../contractors/contractors.service';
import {
  InvoiceKind,
  InvoiceQuery,
  InvoicesService,
  InvoiceStatus,
  InvoiceSummary,
  KsefStatus,
  PaymentFilter,
} from '../invoices.service';
import { InvoiceList, PAGE_SIZE } from './invoice-list';

const FIRST_PAGE = 1;
const GROSS = 1230;

const OVERDUE: InvoiceSummary = {
  id: 'overdue-id',
  number: 'FV/2026/10/001',
  status: InvoiceStatus.Issued,
  issueDate: '2026-10-01',
  saleDate: '2026-10-01',
  dueDate: '2026-10-15',
  currency: 'PLN',
  paidOn: null,
  kind: InvoiceKind.Regular,
  buyerName: 'Nowak Sp. z o.o.',
  buyerNip: '7740001454',
  grossTotal: GROSS,
  ksefStatus: KsefStatus.Accepted,
};

const pageOf = (items: InvoiceSummary[]): Page<InvoiceSummary> => ({
  items,
  page: FIRST_PAGE,
  pageSize: PAGE_SIZE,
  totalCount: items.length,
});

describe('InvoiceList', () => {
  const invoices = {
    list: vi.fn<(query: InvoiceQuery) => Promise<Page<InvoiceSummary>>>(),
  };

  beforeEach(() => {
    invoices.list.mockReset();
    invoices.list.mockResolvedValue(pageOf([OVERDUE]));
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: 'invoices', component: InvoiceList }]),
        { provide: InvoicesService, useValue: invoices },
      ],
    });
  });

  it('takes the payment filter from the link, e.g. from the dashboard', async () => {
    const harness = await RouterTestingHarness.create();

    await harness.navigateByUrl('/invoices?payment=Overdue', InvoiceList);
    await harness.fixture.whenStable();

    expect(invoices.list).toHaveBeenCalledWith(
      expect.objectContaining({ payment: PaymentFilter.Overdue }),
    );
    expect(
      harness.routeNativeElement?.querySelector('app-payment-status')?.textContent?.trim(),
    ).toBe('Overdue');
  });

  it('ignores an unknown payment filter in the link', async () => {
    const harness = await RouterTestingHarness.create();

    await harness.navigateByUrl('/invoices?payment=Whatever', InvoiceList);
    await harness.fixture.whenStable();

    expect(invoices.list).toHaveBeenCalledWith(expect.objectContaining({ payment: undefined }));
  });

  it('loads again when the payment filter changes', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/invoices', InvoiceList);
    await harness.fixture.whenStable();
    const loader = TestbedHarnessEnvironment.loader(harness.fixture);

    const select = await loader.getHarness(
      MatSelectHarness.with({ selector: '.payment-filter mat-select' }),
    );
    await select.open();
    await select.clickOptions({ text: 'Paid' });
    await harness.fixture.whenStable();

    expect(invoices.list).toHaveBeenLastCalledWith(
      expect.objectContaining({ payment: PaymentFilter.Paid, page: FIRST_PAGE }),
    );
  });
});
