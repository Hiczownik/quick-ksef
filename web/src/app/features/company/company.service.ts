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
}
