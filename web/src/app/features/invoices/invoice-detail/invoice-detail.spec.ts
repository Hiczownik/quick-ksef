import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { provideRouter, Router } from '@angular/router';
import { of } from 'rxjs';
import { textOf } from '../../../../testing/form-helpers';
import { formatAmount } from '../../../shared/money/decimal';
import {
  DownloadedFile,
  Invoice,
  InvoiceKind,
  InvoicesService,
  InvoiceStatus,
  KsefStatus,
  PaymentMethod,
} from '../invoices.service';
import { InvoiceDetail, KSEF_POLL_INTERVAL_MS } from './invoice-detail';

const NET = 1500;
const VAT = 345;
const GROSS = 1845;

const DRAFT: Invoice = {
  id: 'draft-id',
  number: null,
  status: InvoiceStatus.Draft,
  issueDate: null,
  saleDate: '2026-11-20',
  dueDate: '2026-12-04',
  paymentMethod: PaymentMethod.Transfer,
  currency: 'PLN',
  seller: {
    name: 'Kowalski IT',
    nip: '5260250274',
    street: 'ul. Prosta 12/4',
    postalCode: '00-850',
    city: 'Warszawa',
    countryCode: 'PL',
  },
  sellerBankAccount: '61109010140000071219812874',
  buyer: {
    name: 'ORLEN SPÓŁKA AKCYJNA',
    nip: '7740001454',
    street: 'CHEMIKÓW 7',
    postalCode: '09-411',
    city: 'PŁOCK',
    countryCode: 'PL',
  },
  vatExemptionBasis: null,
  lines: [],
  vatSummary: [{ vatRate: '23', net: NET, vat: VAT, gross: GROSS, vatPln: VAT }],
  netTotal: NET,
  vatTotal: VAT,
  grossTotal: GROSS,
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

const ISSUED: Invoice = {
  ...DRAFT,
  status: InvoiceStatus.Issued,
  number: 'FV/2026/11/001',
  issueDate: '2026-11-26',
};

/** A button's visible label, without the icon's ligature name ("edit", "delete"…). */
function labelOf(element: Element): string {
  const copy = element.cloneNode(true);
  if (!(copy instanceof Element)) {
    return '';
  }
  copy.querySelectorAll('mat-icon').forEach((icon) => icon.remove());
  return copy.textContent?.trim() ?? '';
}

const buttonTexts = (fixture: ComponentFixture<InvoiceDetail>): string[] =>
  Array.from(
    (fixture.nativeElement as HTMLElement).querySelectorAll('.actions button, .actions a'),
    labelOf,
  );

describe('InvoiceDetail', () => {
  let fixture: ComponentFixture<InvoiceDetail>;
  const invoices = {
    get: vi.fn<(id: string) => Promise<Invoice>>(),
    issue: vi.fn<(id: string) => Promise<Invoice>>(),
    downloadPdf: vi.fn<(id: string) => Promise<DownloadedFile>>(),
    sendToKsef: vi.fn<(id: string) => Promise<Invoice>>(),
    markPaid: vi.fn<(id: string, paidOn: string) => Promise<Invoice>>(),
    markUnpaid: vi.fn<(id: string) => Promise<Invoice>>(),
    createCorrection: vi.fn<(id: string) => Promise<Invoice>>(),
  };
  /** The confirm dialog answers "yes" unless a test says otherwise. */
  const dialogAnswer = { value: true };

  beforeEach(() => {
    Object.values(invoices).forEach((mock) => mock.mockReset());
    dialogAnswer.value = true;
    TestBed.configureTestingModule({
      imports: [InvoiceDetail],
      providers: [
        provideRouter([]),
        { provide: InvoicesService, useValue: invoices },
        {
          provide: MatDialog,
          useValue: { open: () => ({ afterClosed: () => of(dialogAnswer.value) }) },
        },
      ],
    });
  });

  async function render(invoice: Invoice): Promise<void> {
    invoices.get.mockResolvedValue(invoice);
    fixture = TestBed.createComponent(InvoiceDetail);
    fixture.componentRef.setInput('id', invoice.id);
    await fixture.whenStable();
  }

  function clickAction(text: string): void {
    const button = Array.from(
      (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('.actions button'),
    ).find((element) => element.textContent?.includes(text));
    if (!button) {
      throw new Error(`No "${text}" button.`);
    }
    button.click();
  }

  it('offers edit, delete and issue for a draft', async () => {
    await render(DRAFT);

    expect(textOf(fixture, 'h1')).toBe('Draft invoice');
    expect(buttonTexts(fixture)).toEqual(['Preview PDF', 'Edit', 'Delete', 'Issue']);
  });

  it('offers the PDF, the XML and a correction for an issued invoice', async () => {
    await render(ISSUED);

    expect(textOf(fixture, 'h1')).toBe('Invoice FV/2026/11/001');
    expect(buttonTexts(fixture)).toEqual(['Download PDF', 'XML (KSeF)', 'Correct']);
  });

  it('issues the draft after confirmation and shows its number', async () => {
    invoices.issue.mockResolvedValue(ISSUED);
    await render(DRAFT);

    clickAction('Issue');
    await fixture.whenStable();

    expect(invoices.issue).toHaveBeenCalledWith(DRAFT.id);
    expect(textOf(fixture, 'h1')).toBe('Invoice FV/2026/11/001');
  });

  it('does nothing when the user cancels issuing', async () => {
    dialogAnswer.value = false;
    await render(DRAFT);

    clickAction('Issue');
    await fixture.whenStable();

    expect(invoices.issue).not.toHaveBeenCalled();
  });

  it('shows why issuing failed, e.g. a due date in the past', async () => {
    invoices.issue.mockRejectedValue(
      new HttpErrorResponse({
        status: HttpStatusCode.BadRequest,
        error: {
          title: 'The payment due date is before today. Change it before issuing the invoice.',
        },
      }),
    );
    await render(DRAFT);

    clickAction('Issue');
    await fixture.whenStable();

    expect(textOf(fixture, '[role=alert]')).toContain('due date is before today');
    expect(textOf(fixture, 'h1')).toBe('Draft invoice');
  });

  describe('KSeF', () => {
    const KSEF_NUMBER = '5260250274-20261126-0123456789AB-6B';
    const withKsef = (ksef: Partial<Invoice['ksef']>): Invoice => ({
      ...ISSUED,
      ksef: { ...ISSUED.ksef, ...ksef },
    });

    const ksefButtons = (): string[] =>
      Array.from(
        (fixture.nativeElement as HTMLElement).querySelectorAll('.ksef-actions button'),
        labelOf,
      );

    afterEach(() => vi.useRealTimers());

    it('is not shown for a draft', async () => {
      await render(DRAFT);

      expect((fixture.nativeElement as HTMLElement).querySelector('.ksef')).toBeNull();
    });

    it('sends the invoice and follows it until KSeF accepts it', async () => {
      await render(ISSUED);
      vi.useFakeTimers();
      invoices.sendToKsef.mockResolvedValue(withKsef({ status: KsefStatus.Sending }));
      invoices.get.mockResolvedValue(
        withKsef({ status: KsefStatus.Accepted, ksefNumber: KSEF_NUMBER, hasUpo: true }),
      );

      expect(ksefButtons()).toEqual(['Send to KSeF']);
      (fixture.nativeElement as HTMLElement)
        .querySelector<HTMLButtonElement>('.ksef-actions button')!
        .click();
      await vi.advanceTimersByTimeAsync(KSEF_POLL_INTERVAL_MS);
      // With fake timers whenStable() would wait forever for timers; render explicitly instead.
      await vi.advanceTimersByTimeAsync(0);
      fixture.detectChanges();

      expect(invoices.sendToKsef).toHaveBeenCalledWith(ISSUED.id);
      expect(textOf(fixture, '.ksef-number')).toBe(KSEF_NUMBER);
      expect(ksefButtons()).toEqual(['UPO']);
    });

    it('links to the KSeF verification page of an invoice in KSeF, in a new tab', async () => {
      const verificationUrl =
        'https://qr-test.ksef.mf.gov.pl/invoice/5260250274/26-11-2026/UtQp9Gpc51y-u3xApZjIjgkpZ01js-J8KflSPW8WzIE';
      await render(
        withKsef({
          status: KsefStatus.Accepted,
          ksefNumber: KSEF_NUMBER,
          hasUpo: true,
          verificationUrl,
        }),
      );

      const link = (fixture.nativeElement as HTMLElement).querySelector<HTMLAnchorElement>(
        'a.ksef-verify',
      );
      expect(link?.href).toBe(verificationUrl);
      expect(link?.target).toBe('_blank');
      expect(link?.rel).toBe('noopener noreferrer');
    });

    it('has no verification link before the invoice is in KSeF', async () => {
      await render(ISSUED);

      expect((fixture.nativeElement as HTMLElement).querySelector('a.ksef-verify')).toBeNull();
    });

    it('offers to send again when KSeF could not be reached', async () => {
      await render(
        withKsef({ status: KsefStatus.SendFailed, error: 'KSeF could not be reached.' }),
      );

      expect(textOf(fixture, '.ksef-error')).toBe('KSeF could not be reached.');
      expect(ksefButtons()).toEqual(['Send again']);
    });

    it('explains a rejection and does not offer to send again', async () => {
      await render(withKsef({ status: KsefStatus.Rejected, error: '440 Duplikat faktury' }));

      expect(textOf(fixture, '.ksef')).toContain('correction invoice');
      expect(textOf(fixture, '.ksef-error')).toBe('440 Duplikat faktury');
      expect(ksefButtons()).toEqual([]);
    });
  });

  describe('payment', () => {
    // 27 November 2026, midday in Poland. Only Date is faked: Angular's own timers stay real.
    const NOW = new Date('2026-11-27T11:00:00Z');
    const TODAY = '2026-11-27';
    const PAST_DUE = '2026-11-20';
    const PAID_ON = '2026-11-25';

    const panelText = (): string => textOf(fixture, '.payment-message');

    function clickPanelButton(text: string): void {
      const button = Array.from(
        (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>(
          '.payment button',
        ),
      ).find((element) => element.textContent?.includes(text));
      if (!button) {
        throw new Error(`No "${text}" button in the payment panel.`);
      }
      button.click();
    }

    beforeEach(() => {
      vi.useFakeTimers({ toFake: ['Date'] });
      vi.setSystemTime(NOW);
    });

    afterEach(() => vi.useRealTimers());

    it('is not shown for a draft', async () => {
      await render(DRAFT);

      expect((fixture.nativeElement as HTMLElement).querySelector('.payment')).toBeNull();
    });

    it('marks an unpaid invoice as paid today by default', async () => {
      invoices.markPaid.mockResolvedValue({ ...ISSUED, paidOn: TODAY });
      await render(ISSUED);
      expect(panelText()).toBe(`Not paid yet. Due ${ISSUED.dueDate}.`);

      clickPanelButton('Mark as paid');
      await fixture.whenStable();

      expect(invoices.markPaid).toHaveBeenCalledWith(ISSUED.id, TODAY);
      expect(panelText()).toBe(`Paid on ${TODAY}.`);
    });

    it('says how long an unpaid invoice is overdue', async () => {
      await render({ ...ISSUED, dueDate: PAST_DUE });

      expect(panelText()).toBe(`Overdue: due ${PAST_DUE}, 7 days ago.`);
      expect((fixture.nativeElement as HTMLElement).querySelector('.payment')?.classList).toContain(
        'overdue',
      );
    });

    it('takes a payment back', async () => {
      invoices.markUnpaid.mockResolvedValue(ISSUED);
      await render({ ...ISSUED, paidOn: PAID_ON });
      expect(panelText()).toBe(`Paid on ${PAID_ON}.`);

      clickPanelButton('Mark as unpaid');
      await fixture.whenStable();

      expect(invoices.markUnpaid).toHaveBeenCalledWith(ISSUED.id);
      expect(panelText()).toBe(`Not paid yet. Due ${ISSUED.dueDate}.`);
    });

    it('shows the server rejecting the date under the date field', async () => {
      invoices.markPaid.mockRejectedValue(
        new HttpErrorResponse({
          status: HttpStatusCode.BadRequest,
          error: {
            title: 'The payment date is in the future.',
            errors: { paidOn: ["The payment date can't be in the future."] },
          },
        }),
      );
      await render(ISSUED);

      clickPanelButton('Mark as paid');
      await fixture.whenStable();

      expect(textOf(fixture, '.payment mat-error')).toBe(
        "The payment date can't be in the future.",
      );
      expect((fixture.nativeElement as HTMLElement).querySelector('[role=alert]')).toBeNull();
    });
  });

  describe('foreign currency', () => {
    const RATE = 4.4809;
    const VAT_PLN = 1545.91;
    const EUR_DRAFT: Invoice = {
      ...DRAFT,
      currency: 'EUR',
      vatSummary: [{ vatRate: '23', net: NET, vat: VAT, gross: GROSS, vatPln: null }],
    };
    const EUR_ISSUED: Invoice = {
      ...ISSUED,
      currency: 'EUR',
      vatSummary: [{ vatRate: '23', net: NET, vat: VAT, gross: GROSS, vatPln: VAT_PLN }],
      exchangeRate: {
        currency: 'EUR',
        rate: RATE,
        tableNumber: '229/A/NBP/2026',
        effectiveDate: '2026-11-25',
      },
      vatTotalPln: VAT_PLN,
    };

    it('shows the VAT in PLN and the NBP rate it was converted with', async () => {
      await render(EUR_ISSUED);

      expect(textOf(fixture, '.totals thead')).toContain('VAT in PLN');
      expect(textOf(fixture, '.totals tfoot')).toContain(formatAmount(VAT_PLN));
      expect(textOf(fixture, '.exchange-rate')).toContain('1 EUR = 4,4809 PLN');
      expect(textOf(fixture, '.exchange-rate')).toContain('table 229/A/NBP/2026 of 2026-11-25');
    });

    it('says on a draft that the rate is fixed when issuing', async () => {
      await render(EUR_DRAFT);

      expect(textOf(fixture, '.exchange-rate')).toContain('fixed when the invoice is issued');
      expect(textOf(fixture, '.totals tbody')).toContain('—');
    });

    it('shows nothing about rates on a PLN invoice', async () => {
      await render(ISSUED);

      expect((fixture.nativeElement as HTMLElement).querySelector('.exchange-rate')).toBeNull();
      expect(textOf(fixture, '.totals thead')).not.toContain('VAT in PLN');
    });
  });

  describe('corrections', () => {
    const DIFFERENCE = -369;
    const BEFORE_NET = 1500;
    const AFTER_NET = 1200;
    const HOURS = 10;
    const OLD_PRICE = 150;
    const NEW_PRICE = 120;
    const CORRECTION: Invoice = {
      ...ISSUED,
      id: 'correction-id',
      number: 'KOR/2026/11/001',
      kind: InvoiceKind.Correction,
      grossTotal: DIFFERENCE,
      lines: [
        {
          position: 1,
          name: 'Programowanie',
          quantity: HOURS,
          unit: 'h',
          unitNetPrice: NEW_PRICE,
          vatRate: '23',
          netAmount: AFTER_NET,
        },
      ],
      correction: {
        correctedInvoiceId: ISSUED.id,
        correctedNumber: 'FV/2026/11/001',
        correctedIssueDate: '2026-11-26',
        correctedKsefNumber: null,
        reason: 'Rabat',
        linesBefore: [
          {
            position: 1,
            name: 'Programowanie',
            quantity: HOURS,
            unit: 'h',
            unitNetPrice: OLD_PRICE,
            vatRate: '23',
            netAmount: BEFORE_NET,
          },
        ],
        summaryBefore: [],
        summaryAfter: [],
      },
    };

    it('starts a correction and opens it for editing', async () => {
      const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
      invoices.createCorrection.mockResolvedValue({ ...CORRECTION, status: InvoiceStatus.Draft });
      await render(ISSUED);

      clickAction('Correct');
      await fixture.whenStable();

      expect(invoices.createCorrection).toHaveBeenCalledWith(ISSUED.id);
      expect(navigate).toHaveBeenCalledWith('/invoices/correction-id/correction');
    });

    it('shows what a correction corrects, the items before and after, and the refund', async () => {
      await render(CORRECTION);
      const element = fixture.nativeElement as HTMLElement;

      expect(textOf(fixture, 'h1')).toBe('Correction KOR/2026/11/001');
      expect(textOf(fixture, '.corrects')).toContain(
        'Corrects invoice FV/2026/11/001 of 2026-11-26',
      );
      expect(textOf(fixture, '.corrects')).toContain('Reason: Rabat');
      const captions = Array.from(element.querySelectorAll('app-lines-table caption'), (c) =>
        c.textContent?.trim(),
      );
      expect(captions).toEqual(['Before the correction', 'After the correction']);
      expect(textOf(fixture, '.totals tfoot')).toContain('Difference');
      expect(textOf(fixture, '.to-pay')).toContain('To refund');
      expect(element.querySelector('section.payment')).toBeNull();
      expect(buttonTexts(fixture)).not.toContain('Correct');
    });

    it('edits a draft correction in the correction form', async () => {
      await render({ ...CORRECTION, number: null, status: InvoiceStatus.Draft });

      const edit = (fixture.nativeElement as HTMLElement).querySelector<HTMLAnchorElement>(
        '.actions a',
      );
      expect(edit?.getAttribute('href')).toBe('/invoices/correction-id/correction');
      expect(textOf(fixture, 'h1')).toBe('Draft correction');
    });

    it('lists the corrections of an invoice', async () => {
      await render({
        ...ISSUED,
        corrections: [
          {
            id: 'correction-id',
            number: 'KOR/2026/11/001',
            status: InvoiceStatus.Issued,
            issueDate: '2026-11-27',
            grossTotal: DIFFERENCE,
          },
        ],
      });

      expect(textOf(fixture, '.corrections li')).toContain('KOR/2026/11/001');
      expect(textOf(fixture, '.corrections li')).toContain('of 2026-11-27');
    });
  });
});
