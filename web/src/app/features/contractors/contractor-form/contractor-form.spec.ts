import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { inputValue, query, textOf, type } from '../../../../testing/form-helpers';
import { Contractor, ContractorsService, VatStatus, VatSubject } from '../contractors.service';
import { ContractorForm } from './contractor-form';

const MINISTRY: VatSubject = {
  name: 'MINISTERSTWO FINANSÓW',
  nip: '5260250274',
  status: VatStatus.Active,
  street: 'ŚWIĘTOKRZYSKA 12',
  postalCode: '00-916',
  city: 'WARSZAWA',
};

const NOWAK: Contractor = {
  id: '0195f3a2-0000-7000-8000-000000000002',
  name: 'Nowak Sp. z o.o.',
  nip: '7680002466',
  street: 'ul. Długa 1',
  postalCode: '31-147',
  city: 'Kraków',
  countryCode: 'PL',
};

const LOOKUP_BUTTON = 'button.lookup';
const SUBMIT = 'button[type=submit]';
const NIP = 'input[formControlName=nip]';
const NAME = 'input[formControlName=name]';

describe('ContractorForm', () => {
  let fixture: ComponentFixture<ContractorForm>;
  let navigateByUrl: ReturnType<typeof vi.spyOn>;
  const service = {
    get: vi.fn<(id: string) => Promise<Contractor>>(),
    create: vi.fn<() => Promise<Contractor>>(),
    update: vi.fn<() => Promise<Contractor>>(),
    lookup: vi.fn<(nip: string) => Promise<VatSubject>>(),
  };

  async function render(id?: string): Promise<void> {
    fixture = TestBed.createComponent(ContractorForm);
    fixture.componentRef.setInput('id', id);
    await fixture.whenStable();
  }

  async function click(selector: string): Promise<void> {
    query<HTMLButtonElement>(fixture, selector).click();
    await fixture.whenStable();
  }

  beforeEach(() => {
    Object.values(service).forEach((mock) => mock.mockReset());
    TestBed.configureTestingModule({
      imports: [ContractorForm],
      providers: [provideRouter([]), { provide: ContractorsService, useValue: service }],
    });
    navigateByUrl = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
  });

  it('fills the form from the VAT register', async () => {
    service.lookup.mockResolvedValue(MINISTRY);
    await render();

    type(fixture, NIP, '526-025-02-74');
    await click(LOOKUP_BUTTON);

    expect(service.lookup).toHaveBeenCalledWith('526-025-02-74');
    expect(inputValue(fixture, NAME)).toBe('MINISTERSTWO FINANSÓW');
    expect(inputValue(fixture, 'input[formControlName=postalCode]')).toBe('00-916');
    expect(textOf(fixture, '.lookup-message')).toContain('Active VAT payer');
  });

  it('does not call the register with an invalid NIP', async () => {
    await render();

    type(fixture, NIP, '1234567890');
    await click(LOOKUP_BUTTON);

    expect(service.lookup).not.toHaveBeenCalled();
    expect(textOf(fixture, 'mat-error')).toContain('not a valid NIP');
  });

  it('asks to type the data by hand when the NIP is not in the register', async () => {
    service.lookup.mockRejectedValue(new HttpErrorResponse({ status: HttpStatusCode.NotFound }));
    await render();

    type(fixture, NIP, '1111111111');
    await click(LOOKUP_BUTTON);

    expect(textOf(fixture, '.lookup-message')).toContain('Fill in the data by hand');
  });

  it('warns when the address could not be split into fields', async () => {
    service.lookup.mockResolvedValue({
      ...MINISTRY,
      street: 'SOMEWHERE ODD',
      postalCode: null,
      city: null,
    });
    await render();

    type(fixture, NIP, MINISTRY.nip);
    await click(LOOKUP_BUTTON);

    expect(textOf(fixture, '.lookup-message')).toContain('Check the street, postal code and city');
  });

  it('creates the contractor and goes back to the list', async () => {
    service.lookup.mockResolvedValue(MINISTRY);
    service.create.mockResolvedValue({ ...NOWAK, name: MINISTRY.name, nip: MINISTRY.nip });
    await render();
    type(fixture, NIP, MINISTRY.nip);
    await click(LOOKUP_BUTTON);

    await click(SUBMIT);

    expect(service.create).toHaveBeenCalledWith({
      nip: '5260250274',
      name: 'MINISTERSTWO FINANSÓW',
      street: 'ŚWIĘTOKRZYSKA 12',
      postalCode: '00-916',
      city: 'WARSZAWA',
    });
    expect(navigateByUrl).toHaveBeenCalledWith('/contractors');
  });

  it('shows a duplicate NIP under the NIP field', async () => {
    service.lookup.mockResolvedValue(MINISTRY);
    service.create.mockRejectedValue(
      new HttpErrorResponse({
        status: HttpStatusCode.Conflict,
        error: {
          title: 'You already have a contractor with this NIP.',
          code: 'Contractor.DuplicateNip',
        },
      }),
    );
    await render();
    type(fixture, NIP, MINISTRY.nip);
    await click(LOOKUP_BUTTON);

    await click(SUBMIT);

    expect(textOf(fixture, 'mat-error')).toBe('You already have a contractor with this NIP.');
    expect(navigateByUrl).not.toHaveBeenCalled();
  });

  it('loads an existing contractor and saves changes to it', async () => {
    service.get.mockResolvedValue(NOWAK);
    service.update.mockResolvedValue({ ...NOWAK, name: 'Nowak S.A.' });
    await render(NOWAK.id);

    expect(inputValue(fixture, NAME)).toBe('Nowak Sp. z o.o.');
    type(fixture, NAME, 'Nowak S.A.');
    await click(SUBMIT);

    expect(service.update).toHaveBeenCalledWith(
      NOWAK.id,
      expect.objectContaining({ name: 'Nowak S.A.' }),
    );
    expect(service.create).not.toHaveBeenCalled();
  });
});
