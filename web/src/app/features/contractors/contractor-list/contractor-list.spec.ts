import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { type } from '../../../../testing/form-helpers';
import { Contractor, ContractorQuery, ContractorsService, Page } from '../contractors.service';
import { ContractorList, PAGE_SIZE } from './contractor-list';

const SEARCH_INPUT = 'input[type=search]';
/** Longer than the list's search debounce. */
const AFTER_DEBOUNCE_MS = 500;

const contractor = (name: string): Contractor => ({
  id: `id-${name}`,
  name,
  nip: '7680002466',
  street: 'ul. Długa 1',
  postalCode: '31-147',
  city: 'Kraków',
  countryCode: 'PL',
});

const pageOf = (...names: string[]): Page<Contractor> => ({
  items: names.map(contractor),
  page: 1,
  pageSize: PAGE_SIZE,
  totalCount: names.length,
});

const rowNames = (fixture: ComponentFixture<ContractorList>): string[] =>
  Array.from(
    (fixture.nativeElement as HTMLElement).querySelectorAll('a.name'),
    (a) => a.textContent?.trim() ?? '',
  );

describe('ContractorList', () => {
  let fixture: ComponentFixture<ContractorList>;
  const service = { list: vi.fn<(query: ContractorQuery) => Promise<Page<Contractor>>>() };

  beforeEach(() => {
    vi.useFakeTimers();
    service.list.mockReset();
    TestBed.configureTestingModule({
      imports: [ContractorList],
      providers: [provideRouter([]), { provide: ContractorsService, useValue: service }],
    });
  });

  afterEach(() => vi.useRealTimers());

  async function render(): Promise<void> {
    fixture = TestBed.createComponent(ContractorList);
    await vi.runAllTimersAsync();
    await fixture.whenStable();
  }

  it('shows the first page', async () => {
    service.list.mockResolvedValue(pageOf('Alfa', 'Bravo'));

    await render();

    expect(service.list).toHaveBeenCalledWith({ search: '', page: 1, pageSize: PAGE_SIZE });
    expect(rowNames(fixture)).toEqual(['Alfa', 'Bravo']);
  });

  it('searches once after the user stops typing', async () => {
    service.list.mockResolvedValue(pageOf('Alfa', 'Bravo'));
    await render();
    service.list.mockClear().mockResolvedValue(pageOf('Bravo'));

    type(fixture, SEARCH_INPUT, 'b');
    type(fixture, SEARCH_INPUT, 'br');
    type(fixture, SEARCH_INPUT, 'bra');
    await vi.advanceTimersByTimeAsync(AFTER_DEBOUNCE_MS);
    await fixture.whenStable();

    expect(service.list).toHaveBeenCalledTimes(1);
    expect(service.list).toHaveBeenCalledWith({ search: 'bra', page: 1, pageSize: PAGE_SIZE });
    expect(rowNames(fixture)).toEqual(['Bravo']);
  });

  it('ignores a slow older response that arrives after a newer one', async () => {
    service.list.mockResolvedValue(pageOf());
    await render();

    let finishSlow: (page: Page<Contractor>) => void = () => undefined;
    service.list
      .mockReturnValueOnce(new Promise((resolve) => (finishSlow = resolve)))
      .mockResolvedValueOnce(pageOf('Newer'));

    type(fixture, SEARCH_INPUT, 'old');
    await vi.advanceTimersByTimeAsync(AFTER_DEBOUNCE_MS);
    type(fixture, SEARCH_INPUT, 'new');
    await vi.advanceTimersByTimeAsync(AFTER_DEBOUNCE_MS);
    finishSlow(pageOf('Older'));
    await vi.runAllTimersAsync();
    await fixture.whenStable();

    expect(rowNames(fixture)).toEqual(['Newer']);
  });
});
