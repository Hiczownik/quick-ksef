import { HarnessLoader } from '@angular/cdk/testing';
import { TestbedHarnessEnvironment } from '@angular/cdk/testing/testbed';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { MatSelectHarness } from '@angular/material/select/testing';
import { provideRouter, Router } from '@angular/router';
import { query, textOf, type } from '../../../../testing/form-helpers';
import { settle } from '../../../../testing/settle';
import { THOUSANDS_SEPARATOR } from '../../../shared/money/decimal';
import { Company, CompanyService } from '../../company/company.service';
import { Contractor, ContractorsService, Page } from '../../contractors/contractors.service';
import {
  Invoice,
  InvoiceKind,
  InvoicesService,
  InvoiceStatus,
  KsefStatus,
  PaymentMethod,
  SaveInvoiceRequest,
} from '../invoices.service';
import { InvoiceForm } from './invoice-form';

// One line: 1.5 h × 33.33 = 49.995 → 50.00 net, 23% VAT = 11.50, 61.50 gross.
const HOURS = 1.5;
const HOURLY_RATE = 33.33;
const LINE_NET = 50;
const LINE_VAT = 11.5;
const LINE_GROSS = 61.5;
/** "1 234,50" typed by the user. */
const TYPED_PRICE = 1234.5;

const COMPANY: Company = {
  id: 'company-id',
  name: 'Kowalski IT',
  nip: '5260250274',
  street: 'ul. Prosta 12/4',
  postalCode: '00-850',
  city: 'Warszawa',
  countryCode: 'PL',
  bankAccount: '61109010140000071219812874',
};

const ORLEN: Contractor = {
  id: 'orlen-id',
  name: 'ORLEN SPÓŁKA AKCYJNA',
  nip: '7740001454',
  street: 'CHEMIKÓW 7',
  postalCode: '09-411',
  city: 'PŁOCK',
  countryCode: 'PL',
};

const contractorPage: Page<Contractor> = {
  items: [ORLEN],
  page: 1,
  pageSize: 1,
  totalCount: 1,
};

const DRAFT: Invoice = {
  id: 'draft-id',
  number: null,
  status: InvoiceStatus.Draft,
  issueDate: null,
  saleDate: '2026-11-20',
  dueDate: '2026-12-04',
  paymentMethod: PaymentMethod.Transfer,
  currency: 'PLN',
  seller: { ...COMPANY },
  sellerBankAccount: COMPANY.bankAccount,
  buyer: { ...ORLEN },
  vatExemptionBasis: null,
  lines: [
    {
      position: 1,
      name: 'Programowanie',
      quantity: HOURS,
      unit: 'h',
      unitNetPrice: HOURLY_RATE,
      vatRate: '23',
      netAmount: LINE_NET,
    },
  ],
  vatSummary: [],
  netTotal: LINE_NET,
  vatTotal: LINE_VAT,
  grossTotal: LINE_GROSS,
  ksef: {
    status: KsefStatus.NotSent,
    ksefNumber: null,
    acceptedAt: null,
    error: null,
    hasUpo: false,
    verificationUrl: null,
  },
  paidOn: null,
  exchangeRate: null,
  vatTotalPln: null,
  kind: InvoiceKind.Regular,
  correction: null,
  corrections: [],
};

const SUBMIT = 'button[type=submit]';

/** Money text with a plain space, so expectations read like the screen. */
const plain = (text: string): string => text.replaceAll(THOUSANDS_SEPARATOR, ' ');

const lineInput = (index: number, control: string): string =>
  `.line:nth-child(${index + 1}) input[formControlName=${control}]`;

describe('InvoiceForm', () => {
  let fixture: ComponentFixture<InvoiceForm>;
  let harnesses: HarnessLoader;
  let navigateByUrl: ReturnType<typeof vi.spyOn>;
  const invoices = {
    get: vi.fn<(id: string) => Promise<Invoice>>(),
    create: vi.fn<(request: SaveInvoiceRequest) => Promise<Invoice>>(),
    update: vi.fn<(id: string, request: SaveInvoiceRequest) => Promise<Invoice>>(),
  };
  const companies = { get: vi.fn<() => Promise<Company | null>>() };
  const contractors = { list: vi.fn<() => Promise<Page<Contractor>>>() };

  beforeEach(() => {
    [...Object.values(invoices), companies.get, contractors.list].forEach((mock) =>
      mock.mockReset(),
    );
    companies.get.mockResolvedValue(COMPANY);
    contractors.list.mockResolvedValue(contractorPage);
    invoices.create.mockResolvedValue(DRAFT);

    TestBed.configureTestingModule({
      imports: [InvoiceForm],
      providers: [
        provideRouter([]),
        { provide: InvoicesService, useValue: invoices },
        { provide: CompanyService, useValue: companies },
        { provide: ContractorsService, useValue: contractors },
      ],
    });
    navigateByUrl = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
  });

  async function render(id?: string): Promise<void> {
    fixture = TestBed.createComponent(InvoiceForm);
    fixture.componentRef.setInput('id', id);
    harnesses = TestbedHarnessEnvironment.loader(fixture);
    // ngOnInit loads the company and contractors with plain promises, which whenStable() does not track.
    await settle();
    await fixture.whenStable();
  }

  /** Picks an option in a mat-select the way a user does: open it, click the option. */
  async function select(selector: string, option: string): Promise<void> {
    const dropdown = await harnesses.getHarness(MatSelectHarness.with({ selector }));
    await dropdown.open();
    await dropdown.clickOptions({ text: option });
    await fixture.whenStable();
  }

  async function submit(): Promise<void> {
    query<HTMLButtonElement>(fixture, SUBMIT).click();
    await fixture.whenStable();
  }

  it('recalculates the totals while the user types, with Polish decimal commas', async () => {
    await render();

    type(fixture, lineInput(0, 'quantity'), '1,5');
    type(fixture, lineInput(0, 'unitNetPrice'), '33,33');
    await fixture.whenStable();

    expect(plain(textOf(fixture, '.line .net'))).toBe('50,00');
    expect(plain(textOf(fixture, '.to-pay strong'))).toBe('61,50 PLN');
  });

  it('asks for the exemption basis only when an item is VAT-exempt', async () => {
    await render();
    expect(
      fixture.nativeElement.querySelector('input[formControlName=vatExemptionBasis]'),
    ).toBeNull();

    await select('.line:nth-child(1) .vat-select', 'zw (exempt)');

    expect(query(fixture, 'input[formControlName=vatExemptionBasis]')).toBeTruthy();
  });

  it('sends the typed amounts as numbers and opens the saved draft', async () => {
    await render();
    await select('.buyer-select', `${ORLEN.name} · NIP ${ORLEN.nip}`);
    type(fixture, lineInput(0, 'name'), 'Programowanie');
    type(fixture, lineInput(0, 'quantity'), '1,5');
    type(fixture, lineInput(0, 'unitNetPrice'), '1 234,50');

    await submit();

    expect(invoices.create).toHaveBeenCalledWith(
      expect.objectContaining({
        contractorId: ORLEN.id,
        paymentMethod: PaymentMethod.Transfer,
        vatExemptionBasis: null,
        lines: [
          {
            name: 'Programowanie',
            quantity: HOURS,
            unit: 'szt.',
            unitNetPrice: TYPED_PRICE,
            vatRate: '23',
          },
        ],
      }),
    );
    expect(navigateByUrl).toHaveBeenCalledWith('/invoices/draft-id');
  });

  it('sends the chosen currency and explains how the VAT gets into PLN', async () => {
    await render();
    await select('.buyer-select', `${ORLEN.name} · NIP ${ORLEN.nip}`);
    type(fixture, lineInput(0, 'name'), 'Development');
    type(fixture, lineInput(0, 'unitNetPrice'), '100');
    expect(fixture.nativeElement.querySelector('.currency mat-hint')).toBeNull(); // PLN needs no rate

    await select('.currency mat-select', 'EUR');
    await submit();

    expect(textOf(fixture, '.currency mat-hint')).toContain('NBP rate');
    expect(plain(textOf(fixture, '.to-pay strong'))).toBe('123,00 EUR');
    expect(invoices.create).toHaveBeenCalledWith(expect.objectContaining({ currency: 'EUR' }));
  });

  it('keeps the currency of a saved draft', async () => {
    invoices.get.mockResolvedValue({ ...DRAFT, currency: 'USD' });
    invoices.update.mockResolvedValue(DRAFT);
    await render(DRAFT.id);

    await submit();

    expect(invoices.update).toHaveBeenCalledWith(
      DRAFT.id,
      expect.objectContaining({ currency: 'USD' }),
    );
  });

  it('does not send a form with invalid amounts', async () => {
    await render();
    await select('.buyer-select', `${ORLEN.name} · NIP ${ORLEN.nip}`);
    type(fixture, lineInput(0, 'name'), 'Programowanie');
    type(fixture, lineInput(0, 'unitNetPrice'), '12,345');

    await submit();

    expect(invoices.create).not.toHaveBeenCalled();
    expect(textOf(fixture, '.line mat-error')).toContain('at most 2 decimal places');
  });

  it('defaults to cash when the company has no bank account', async () => {
    companies.get.mockResolvedValue({ ...COMPANY, bankAccount: null });

    await render();

    expect(textOf(fixture, '.payment .hint')).toContain('Add a bank account');
    expect(
      query(fixture, '.payment mat-button-toggle:first-child button').hasAttribute('disabled'),
    ).toBe(true);
  });

  it('loads a draft and finds its contractor again by NIP', async () => {
    invoices.get.mockResolvedValue(DRAFT);
    invoices.update.mockResolvedValue(DRAFT);
    await render(DRAFT.id);

    expect(query<HTMLInputElement>(fixture, lineInput(0, 'quantity')).value).toBe('1,5');
    await submit();

    expect(invoices.update).toHaveBeenCalledWith(
      DRAFT.id,
      expect.objectContaining({ contractorId: ORLEN.id, saleDate: '2026-11-20' }),
    );
  });

  it('shows a notice instead of the form without a company profile', async () => {
    companies.get.mockResolvedValue(null);

    await render();

    expect(textOf(fixture, '.notice')).toContain('company profile first');
    expect(fixture.nativeElement.querySelector('form')).toBeNull();
  });

  it('shows a notice instead of the form for an issued invoice', async () => {
    invoices.get.mockResolvedValue({
      ...DRAFT,
      status: InvoiceStatus.Issued,
      number: 'FV/2026/11/001',
    });

    await render(DRAFT.id);

    expect(textOf(fixture, '.notice')).toContain("is issued and can't be changed");
    expect(fixture.nativeElement.querySelector('form')).toBeNull();
  });
});
