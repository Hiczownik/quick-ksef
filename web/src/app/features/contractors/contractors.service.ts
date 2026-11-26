import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export interface Contractor {
  readonly id: string;
  readonly name: string;
  readonly nip: string;
  readonly street: string;
  readonly postalCode: string;
  readonly city: string;
  readonly countryCode: string;
}

export type SaveContractorRequest = Omit<Contractor, 'id' | 'countryCode'>;

/** One page of a list, as every list endpoint of the API returns it. */
export interface Page<TItem> {
  readonly items: readonly TItem[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

export interface ContractorQuery {
  readonly search?: string;
  /** 1-based, like the API. */
  readonly page: number;
  readonly pageSize: number;
}

export const VatStatus = { Active: 'Active', Exempt: 'Exempt', Other: 'Other' } as const;
export type VatStatus = (typeof VatStatus)[keyof typeof VatStatus];

/**
 * A business found in the Ministry of Finance VAT register. The address parts are null when the
 * register's one-line address couldn't be split; then the whole line is in "street".
 */
export interface VatSubject {
  readonly name: string;
  readonly nip: string;
  readonly status: VatStatus;
  readonly street: string | null;
  readonly postalCode: string | null;
  readonly city: string | null;
}

const CONTRACTORS_API = '/api/contractors';

@Injectable({ providedIn: 'root' })
export class ContractorsService {
  private readonly http = inject(HttpClient);

  list(query: ContractorQuery): Promise<Page<Contractor>> {
    const params = new HttpParams({
      fromObject: {
        page: query.page,
        pageSize: query.pageSize,
        ...(query.search ? { search: query.search } : {}),
      },
    });
    return firstValueFrom(this.http.get<Page<Contractor>>(CONTRACTORS_API, { params }));
  }

  get(id: string): Promise<Contractor> {
    return firstValueFrom(this.http.get<Contractor>(`${CONTRACTORS_API}/${id}`));
  }

  create(contractor: SaveContractorRequest): Promise<Contractor> {
    return firstValueFrom(this.http.post<Contractor>(CONTRACTORS_API, contractor));
  }

  update(id: string, contractor: SaveContractorRequest): Promise<Contractor> {
    return firstValueFrom(this.http.put<Contractor>(`${CONTRACTORS_API}/${id}`, contractor));
  }

  async delete(id: string): Promise<void> {
    await firstValueFrom(this.http.delete(`${CONTRACTORS_API}/${id}`));
  }

  /** Looks the NIP up in the VAT register (Biała lista). Nothing is saved. */
  lookup(nip: string): Promise<VatSubject> {
    const params = new HttpParams({ fromObject: { nip } });
    return firstValueFrom(this.http.get<VatSubject>(`${CONTRACTORS_API}/lookup`, { params }));
  }
}
