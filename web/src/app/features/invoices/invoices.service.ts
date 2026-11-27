import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Page } from '../contractors/contractors.service';

export const InvoiceStatus = { Draft: 'Draft', Issued: 'Issued' } as const;
export type InvoiceStatus = (typeof InvoiceStatus)[keyof typeof InvoiceStatus];

/** A sales invoice, or a correction of one (faktura korygująca, numbered KOR/…). */
export const InvoiceKind = { Regular: 'Regular', Correction: 'Correction' } as const;
export type InvoiceKind = (typeof InvoiceKind)[keyof typeof InvoiceKind];

export const PaymentMethod = { Transfer: 'Transfer', Cash: 'Cash' } as const;
export type PaymentMethod = (typeof PaymentMethod)[keyof typeof PaymentMethod];

/** Where an issued invoice is on its way into KSeF (same values as the API's KsefStatus). */
export const KsefStatus = {
  NotSent: 'NotSent',
  Sending: 'Sending',
  Sent: 'Sent',
  Accepted: 'Accepted',
  Rejected: 'Rejected',
  SendFailed: 'SendFailed',
} as const;
export type KsefStatus = (typeof KsefStatus)[keyof typeof KsefStatus];

/** Statuses in which a background job is still working on the invoice. */
export const KSEF_IN_PROGRESS: readonly KsefStatus[] = [KsefStatus.Sending, KsefStatus.Sent];

/** Statuses from which "Send to KSeF" is allowed. */
export const KSEF_SENDABLE: readonly KsefStatus[] = [KsefStatus.NotSent, KsefStatus.SendFailed];

export interface KsefInfo {
  readonly status: KsefStatus;
  /** Set once KSeF has accepted the invoice. */
  readonly ksefNumber: string | null;
  readonly acceptedAt: string | null;
  /** Why the last attempt failed or KSeF rejected the invoice. */
  readonly error: string | null;
  readonly hasUpo: boolean;
  /**
   * The link in the invoice's QR verification code (KOD I), on the Ministry's site: shows whether the invoice is in
   * KSeF, unchanged. Set once the invoice has been sent and KSeF hasn't rejected it.
   */
  readonly verificationUrl: string | null;
}

export interface InvoiceParty {
  readonly name: string;
  readonly nip: string;
  readonly street: string;
  readonly postalCode: string;
  readonly city: string;
  readonly countryCode: string;
}

export interface InvoiceLine {
  readonly position: number;
  readonly name: string;
  readonly quantity: number;
  readonly unit: string;
  readonly unitNetPrice: number;
  readonly vatRate: string;
  readonly netAmount: number;
}

export interface VatRateTotal {
  readonly vatRate: string;
  readonly net: number;
  readonly vat: number;
  readonly gross: number;
  /** The VAT in PLN; null on a foreign-currency draft (the NBP rate is fixed when issuing). */
  readonly vatPln: number | null;
}

/** The NBP average rate a foreign-currency invoice's VAT was converted with: 1 currency = rate PLN. */
export interface ExchangeRate {
  readonly currency: string;
  readonly rate: number;
  /** e.g. "230/A/NBP/2026". */
  readonly tableNumber: string;
  readonly effectiveDate: string;
}

/** What a correction corrects, and its lines and totals before (after = the invoice's own lines and totals). */
export interface CorrectionInfo {
  readonly correctedInvoiceId: string;
  readonly correctedNumber: string | null;
  readonly correctedIssueDate: string | null;
  /** Null when the corrected invoice was issued outside KSeF (or the correction is still a draft). */
  readonly correctedKsefNumber: string | null;
  readonly reason: string | null;
  readonly linesBefore: readonly InvoiceLine[];
  readonly summaryBefore: readonly VatRateTotal[];
  readonly summaryAfter: readonly VatRateTotal[];
}

/** One correction of an invoice, listed on the invoice's page. */
export interface CorrectionSummary {
  readonly id: string;
  readonly number: string | null;
  readonly status: InvoiceStatus;
  readonly issueDate: string | null;
  readonly grossTotal: number;
}

/** GET /api/invoices/{id}. Dates are calendar days ("2026-11-26"). */
export interface Invoice {
  readonly id: string;
  /** Null while the invoice is a draft. */
  readonly number: string | null;
  readonly status: InvoiceStatus;
  readonly issueDate: string | null;
  readonly saleDate: string;
  readonly dueDate: string;
  readonly paymentMethod: PaymentMethod;
  readonly currency: string;
  readonly seller: InvoiceParty;
  readonly sellerBankAccount: string | null;
  readonly buyer: InvoiceParty;
  readonly vatExemptionBasis: string | null;
  readonly lines: readonly InvoiceLine[];
  readonly vatSummary: readonly VatRateTotal[];
  readonly netTotal: number;
  readonly vatTotal: number;
  readonly grossTotal: number;
  readonly ksef: KsefInfo;
  /** The day the buyer paid; null while unpaid (and always for a draft). */
  readonly paidOn: string | null;
  /** Set when a foreign-currency invoice is issued; null for PLN invoices and drafts. */
  readonly exchangeRate: ExchangeRate | null;
  /** The VAT total in PLN; null on a foreign-currency draft. */
  readonly vatTotalPln: number | null;
  readonly kind: InvoiceKind;
  /** Set on a correction; its totals and VAT summary are the differences (after minus before). */
  readonly correction: CorrectionInfo | null;
  /** A regular invoice's corrections, oldest first. */
  readonly corrections: readonly CorrectionSummary[];
}

/** One row of GET /api/invoices. */
export type InvoiceSummary = Pick<
  Invoice,
  'id' | 'number' | 'status' | 'issueDate' | 'saleDate' | 'dueDate' | 'currency' | 'paidOn' | 'kind'
> & {
  readonly buyerName: string;
  readonly buyerNip: string;
  readonly grossTotal: number;
  readonly ksefStatus: KsefStatus;
};

export interface SaveInvoiceLine {
  readonly name: string;
  readonly quantity: number;
  readonly unit: string;
  readonly unitNetPrice: number;
  readonly vatRate: string;
}

/** POST /api/invoices and PUT /api/invoices/{id}. Seller data comes from the company profile on the server. */
export interface SaveInvoiceRequest {
  readonly contractorId: string;
  readonly saleDate: string;
  readonly dueDate: string;
  readonly paymentMethod: PaymentMethod;
  readonly vatExemptionBasis: string | null;
  readonly lines: readonly SaveInvoiceLine[];
  /** PLN or a currency from CURRENCIES. */
  readonly currency: string;
}

/** The list's payment filter (the API's PaymentFilter). Any of them shows issued invoices only. */
export const PaymentFilter = { Paid: 'Paid', Unpaid: 'Unpaid', Overdue: 'Overdue' } as const;
export type PaymentFilter = (typeof PaymentFilter)[keyof typeof PaymentFilter];

/** PUT /api/invoices/{id}/correction. No lines cancels the invoice. */
export interface UpdateCorrectionRequest {
  readonly correctionReason: string | null;
  readonly vatExemptionBasis: string | null;
  readonly lines: readonly SaveInvoiceLine[];
}

export interface InvoiceQuery {
  readonly status?: InvoiceStatus;
  readonly payment?: PaymentFilter;
  readonly search?: string;
  /** 1-based, like the API. */
  readonly page: number;
  readonly pageSize: number;
}

export interface DownloadedFile {
  readonly content: Blob;
  readonly fileName: string;
}

const INVOICES_API = '/api/invoices';
const FALLBACK_FILE_NAME = 'invoice';

/** Downloadable files of an invoice; each value is also the endpoint path. */
export const DownloadFormat = { Pdf: 'pdf', Xml: 'xml', Upo: 'upo' } as const;
export type DownloadFormat = (typeof DownloadFormat)[keyof typeof DownloadFormat];

/** The UPO is an XML document too. */
const EXTENSION: Readonly<Record<DownloadFormat, string>> = { pdf: 'pdf', xml: 'xml', upo: 'xml' };

// The plain file name in a Content-Disposition header.
// Matches 'attachment; filename=FV_2026_11_001.pdf; filename*=…' → "FV_2026_11_001.pdf"; also 'filename="a b.pdf"' → "a b.pdf".
// https://regex101.com/?flavor=javascript&regex=filename%3D%22%3F(%5B%5E%22%3B%5D%2B)%22%3F&flags=gm&testString=attachment%3B%20filename%3DFV_2026_11_001.pdf%3B%20filename*%3DUTF-8%27%27FV_2026_11_001.pdf%0Aattachment%3B%20filename%3D%22a%20b.pdf%22
const FILE_NAME = /filename="?([^";]+)"?/;

/** The file name the API sent, or "invoice.pdf" / "invoice.xml" when the header has none. */
export function fileNameFrom(contentDisposition: string | null, format: DownloadFormat): string {
  return (
    contentDisposition?.match(FILE_NAME)?.[1]?.trim() ||
    `${FALLBACK_FILE_NAME}.${EXTENSION[format]}`
  );
}

@Injectable({ providedIn: 'root' })
export class InvoicesService {
  private readonly http = inject(HttpClient);

  list(query: InvoiceQuery): Promise<Page<InvoiceSummary>> {
    const params = new HttpParams({
      fromObject: {
        page: query.page,
        pageSize: query.pageSize,
        ...(query.status ? { status: query.status } : {}),
        ...(query.search ? { search: query.search } : {}),
        ...(query.payment ? { payment: query.payment } : {}),
      },
    });
    return firstValueFrom(this.http.get<Page<InvoiceSummary>>(INVOICES_API, { params }));
  }

  get(id: string): Promise<Invoice> {
    return firstValueFrom(this.http.get<Invoice>(`${INVOICES_API}/${id}`));
  }

  create(invoice: SaveInvoiceRequest): Promise<Invoice> {
    return firstValueFrom(this.http.post<Invoice>(INVOICES_API, invoice));
  }

  update(id: string, invoice: SaveInvoiceRequest): Promise<Invoice> {
    return firstValueFrom(this.http.put<Invoice>(`${INVOICES_API}/${id}`, invoice));
  }

  async delete(id: string): Promise<void> {
    await firstValueFrom(this.http.delete(`${INVOICES_API}/${id}`));
  }

  /** Gives the draft its number and today's date. After this the invoice can't be changed. */
  issue(id: string): Promise<Invoice> {
    return firstValueFrom(this.http.post<Invoice>(`${INVOICES_API}/${id}/issue`, null));
  }

  downloadPdf(id: string): Promise<DownloadedFile> {
    return this.download(id, DownloadFormat.Pdf);
  }

  /** The issued invoice as FA(3) XML, the structured format KSeF accepts. */
  downloadXml(id: string): Promise<DownloadedFile> {
    return this.download(id, DownloadFormat.Xml);
  }

  /** KSeF's official confirmation of receipt (UPO), an XML signed by the Ministry of Finance. */
  downloadUpo(id: string): Promise<DownloadedFile> {
    return this.download(id, DownloadFormat.Upo);
  }

  /** Starts a correction of an issued invoice: a draft with the invoice's current lines. */
  createCorrection(invoiceId: string): Promise<Invoice> {
    return firstValueFrom(
      this.http.post<Invoice>(`${INVOICES_API}/${invoiceId}/corrections`, null),
    );
  }

  updateCorrection(id: string, request: UpdateCorrectionRequest): Promise<Invoice> {
    return firstValueFrom(this.http.put<Invoice>(`${INVOICES_API}/${id}/correction`, request));
  }

  /** Records that the buyer paid the issued invoice on the given day (not in the future). */
  markPaid(id: string, paidOn: string): Promise<Invoice> {
    return firstValueFrom(this.http.put<Invoice>(`${INVOICES_API}/${id}/payment`, { paidOn }));
  }

  /** Takes a recorded payment back, e.g. after marking the wrong invoice. */
  markUnpaid(id: string): Promise<Invoice> {
    return firstValueFrom(this.http.delete<Invoice>(`${INVOICES_API}/${id}/payment`));
  }

  /** Queues an issued invoice for KSeF; a background job sends it and checks its status. */
  sendToKsef(id: string): Promise<Invoice> {
    return firstValueFrom(this.http.post<Invoice>(`${INVOICES_API}/${id}/ksef`, null));
  }

  /**
   * Files are fetched through HttpClient, not opened as a plain link, because the API needs the access
   * token in the Authorization header and the token is never in a cookie.
   */
  private async download(id: string, format: DownloadFormat): Promise<DownloadedFile> {
    const response = await firstValueFrom(
      this.http.get(`${INVOICES_API}/${id}/${format}`, {
        observe: 'response',
        responseType: 'blob',
      }),
    );
    if (!response.body) {
      throw new Error(`The ${format} response was empty.`);
    }
    return {
      content: response.body,
      fileName: fileNameFrom(response.headers.get('Content-Disposition'), format),
    };
  }
}
