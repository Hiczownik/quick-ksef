import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { textOf, type } from '../../../../testing/form-helpers';
import { formatAmount } from '../../../shared/money/decimal';
import { Notifier } from '../../../shared/notifier';
import {
  Invoice,
  InvoiceKind,
  InvoicesService,
  InvoiceStatus,
  PaymentMethod,
  UpdateCorrectionRequest,
} from '../invoices.service';
import { CorrectionForm } from './correction-form';

const HOURS = 10;
const OLD_PRICE = 150;
const NEW_PRICE = 120;
const BEFORE_NET = 1500;
const BEFORE_VAT = 345;
const BEFORE_GROSS = 1845;
const REFUND = 369;

const LINE = {
  position: 1,
  name: 'Programowanie',
  quantity: HOURS,
  unit: 'h',
  unitNetPrice: OLD_PRICE,
  vatRate: '23',
  netAmount: BEFORE_NET,
};

const PARTY = {
  name: 'Nowak Sp. z o.o.',
  nip: '7740001454',
  street: 'ul. Długa 1',
  postalCode: '31-147',
  city: 'Kraków',
  countryCode: 'PL',
};

const DRAFT_CORRECTION: Invoice = {
  id: 'correction-id',
  number: null,
  status: InvoiceStatus.Draft,
  issueDate: null,
  saleDate: '2026-11-26',
  dueDate: '2026-12-10',
  paymentMethod: PaymentMethod.Cash,
  currency: 'PLN',
  seller: PARTY,
  sellerBankAccount: null,
  buyer: PARTY,
  vatExemptionBasis: null,
  lines: [LINE],
  vatSummary: [],
  netTotal: 0,
  vatTotal: 0,
  grossTotal: 0,
  ksef: {
    status: 'NotSent',
    ksefNumber: null,
    acceptedAt: null,
    error: null,
    hasUpo: false,
    verificationUrl: null,
  },
  paidOn: null,
  exchangeRate: null,
  vatTotalPln: null,
  kind: InvoiceKind.Correction,
  correction: {
    correctedInvoiceId: 'invoice-id',
    correctedNumber: 'FV/2026/11/001',
    correctedIssueDate: '2026-11-26',
    correctedKsefNumber: null,
    reason: null,
    linesBefore: [LINE],
    summaryBefore: [
      { vatRate: '23', net: BEFORE_NET, vat: BEFORE_VAT, gross: BEFORE_GROSS, vatPln: BEFORE_VAT },
    ],
    summaryAfter: [],
  },
  corrections: [],
};

describe('CorrectionForm', () => {
  let fixture: ComponentFixture<CorrectionForm>;
  const invoices = {
    get: vi.fn<(id: string) => Promise<Invoice>>(),
    updateCorrection: vi.fn<(id: string, request: UpdateCorrectionRequest) => Promise<Invoice>>(),
  };
  let navigateByUrl: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    Object.values(invoices).forEach((mock) => mock.mockReset());
    invoices.get.mockResolvedValue(DRAFT_CORRECTION);
    TestBed.configureTestingModule({
      imports: [CorrectionForm],
      providers: [
        provideRouter([]),
        { provide: InvoicesService, useValue: invoices },
        { provide: Notifier, useValue: { show: vi.fn() } },
      ],
    });
    navigateByUrl = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
  });

  async function render(): Promise<HTMLElement> {
    fixture = TestBed.createComponent(CorrectionForm);
    fixture.componentRef.setInput('id', DRAFT_CORRECTION.id);
    await fixture.whenStable();
    await fixture.whenStable();
    return fixture.nativeElement as HTMLElement;
  }

  const priceInput = (element: HTMLElement): HTMLInputElement =>
    element.querySelector<HTMLInputElement>('.line input[formControlName=unitNetPrice]')!;

  function submit(element: HTMLElement): Promise<void> {
    element.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    return fixture.whenStable();
  }

  it('shows what is corrected and starts with the items unchanged', async () => {
    const element = await render();

    expect(textOf(fixture, 'h1')).toBe('Correction of FV/2026/11/001');
    expect(textOf(fixture, '.corrects')).toContain('Nowak Sp. z o.o.');
    expect(textOf(fixture, 'app-lines-table tbody')).toContain('Programowanie');
    expect(priceInput(element).value).toBe(String(OLD_PRICE));
    expect(textOf(fixture, '.outcome')).toBe('No change yet');
  });

  it('shows the difference while the user types a lower price', async () => {
    const element = await render();

    type(fixture, '.line input[formControlName=unitNetPrice]', String(NEW_PRICE));
    await fixture.whenStable();

    expect(priceInput(element).value).toBe(String(NEW_PRICE));
    expect(textOf(fixture, '.outcome')).toBe(`To refund: ${formatAmount(REFUND)} PLN`);
  });

  it('can remove every item to cancel the invoice', async () => {
    const element = await render();

    element.querySelector<HTMLButtonElement>('.line .remove')!.click();
    await fixture.whenStable();

    expect(element.querySelectorAll('.line')).toHaveLength(0);
    expect(textOf(fixture, '.outcome')).toBe(`To refund: ${formatAmount(BEFORE_GROSS)} PLN`);
  });

  it('saves the reason and the items after, then opens the correction', async () => {
    invoices.updateCorrection.mockResolvedValue(DRAFT_CORRECTION);
    const element = await render();
    type(fixture, 'input[formControlName=correctionReason]', ' Rabat ');
    type(fixture, '.line input[formControlName=unitNetPrice]', String(NEW_PRICE));

    await submit(element);

    expect(invoices.updateCorrection).toHaveBeenCalledWith(DRAFT_CORRECTION.id, {
      correctionReason: 'Rabat',
      vatExemptionBasis: null,
      lines: [
        {
          name: 'Programowanie',
          quantity: HOURS,
          unit: 'h',
          unitNetPrice: NEW_PRICE,
          vatRate: '23',
        },
      ],
    });
    expect(navigateByUrl).toHaveBeenCalledWith('/invoices/correction-id');
  });

  it('shows why saving failed', async () => {
    invoices.updateCorrection.mockRejectedValue(
      new HttpErrorResponse({
        status: HttpStatusCode.Conflict,
        error: { title: "An issued invoice can't be changed or deleted." },
      }),
    );
    const element = await render();

    await submit(element);

    expect(textOf(fixture, '[role=alert]')).toContain("can't be changed");
  });

  it('is not a form for an issued correction', async () => {
    invoices.get.mockResolvedValue({
      ...DRAFT_CORRECTION,
      number: 'KOR/2026/11/001',
      status: InvoiceStatus.Issued,
    });

    const element = await render();

    expect(textOf(fixture, '.notice')).toContain('KOR/2026/11/001 is issued');
    expect(element.querySelector('form')).toBeNull();
  });
});
