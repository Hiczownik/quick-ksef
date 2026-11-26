import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { textOf } from '../../../../testing/form-helpers';
import {
  DownloadedFile,
  Invoice,
  InvoicesService,
  InvoiceStatus,
  PaymentMethod,
} from '../invoices.service';
import { InvoiceDetail } from './invoice-detail';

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
  vatSummary: [{ vatRate: '23', net: NET, vat: VAT, gross: GROSS }],
  netTotal: NET,
  vatTotal: VAT,
  grossTotal: GROSS,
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

  it('offers only the PDF for an issued invoice', async () => {
    await render(ISSUED);

    expect(textOf(fixture, 'h1')).toBe('Invoice FV/2026/11/001');
    expect(buttonTexts(fixture)).toEqual(['Download PDF', 'XML (KSeF)']);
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
});
