import { HttpClient, HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';

/** The user's own company, as returned by GET /api/company. */
export interface Company {
  readonly id: string;
  readonly name: string;
  readonly nip: string;
  readonly street: string;
  readonly postalCode: string;
  readonly city: string;
  readonly countryCode: string;
  readonly bankAccount: string | null;
}

/** What the company form sends to PUT /api/company. */
export type SaveCompanyRequest = Omit<Company, 'id' | 'countryCode'>;

const COMPANY_API = '/api/company';
const KSEF_API = `${COMPANY_API}/ksef`;

/** GET /api/company/ksef: whether invoices can be sent to KSeF, and to which environment. */
export interface KsefConnection {
  readonly connected: boolean;
  readonly connectedAt: string | null;
  /** "Fake", "Test", "Demo" or "Production". */
  readonly environment: string;
  /** True on the TEST environment, where the API can create a token itself. */
  readonly canCreateTestToken: boolean;
}

@Injectable({ providedIn: 'root' })
export class CompanyService {
  private readonly http = inject(HttpClient);

  /** The company, or null when the profile hasn't been filled in yet (the API answers 404). */
  async get(): Promise<Company | null> {
    try {
      return await firstValueFrom(this.http.get<Company>(COMPANY_API));
    } catch (error) {
      if (error instanceof HttpErrorResponse && error.status === HttpStatusCode.NotFound) {
        return null;
      }
      throw error;
    }
  }

  /** Creates the company on the first call, updates it afterwards. */
  save(company: SaveCompanyRequest): Promise<Company> {
    return firstValueFrom(this.http.put<Company>(COMPANY_API, company));
  }

  getKsefConnection(): Promise<KsefConnection> {
    return firstValueFrom(this.http.get<KsefConnection>(KSEF_API));
  }

  /** Saves a KSeF token from the Ministry's app; the API checks with KSeF that it works first. */
  connectKsef(token: string): Promise<KsefConnection> {
    return firstValueFrom(this.http.put<KsefConnection>(KSEF_API, { token }));
  }

  /** TEST environment only: the API creates a token itself with a self-signed certificate. */
  createKsefTestToken(): Promise<KsefConnection> {
    return firstValueFrom(this.http.post<KsefConnection>(`${KSEF_API}/test-token`, null));
  }

  disconnectKsef(): Promise<KsefConnection> {
    return firstValueFrom(this.http.delete<KsefConnection>(KSEF_API));
  }
}
