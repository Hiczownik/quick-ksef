import { ComponentFixture, TestBed } from '@angular/core/testing';
import { inputValue, query, textOf, type } from '../../../testing/form-helpers';
import { Company, CompanyService } from './company.service';
import { CompanyPage } from './company-page';

const COMPANY: Company = {
  id: '0195f3a2-0000-7000-8000-000000000003',
  name: 'Kowalski IT',
  nip: '5260250274',
  street: 'ul. Prosta 12/4',
  postalCode: '00-850',
  city: 'Warszawa',
  countryCode: 'PL',
  bankAccount: null,
};

describe('CompanyPage', () => {
  let fixture: ComponentFixture<CompanyPage>;
  const service = {
    get: vi.fn<() => Promise<Company | null>>(),
    save: vi.fn<() => Promise<Company>>(),
  };

  async function render(): Promise<void> {
    fixture = TestBed.createComponent(CompanyPage);
    await fixture.whenStable();
  }

  beforeEach(() => {
    service.get.mockReset();
    service.save.mockReset();
    TestBed.configureTestingModule({
      imports: [CompanyPage],
      providers: [{ provide: CompanyService, useValue: service }],
    });
  });

  it('asks to fill in the profile when there is none yet', async () => {
    service.get.mockResolvedValue(null);

    await render();

    expect(textOf(fixture, '[role=status]')).toContain('Fill in your company details first');
  });

  it('shows the saved profile', async () => {
    service.get.mockResolvedValue(COMPANY);

    await render();

    expect(inputValue(fixture, 'input[formControlName=nip]')).toBe('5260250274');
    expect(fixture.nativeElement.querySelector('[role=status]')).toBeNull();
  });

  it('sends an empty bank account as null and shows the normalized values', async () => {
    service.get.mockResolvedValue(null);
    service.save.mockResolvedValue(COMPANY);
    await render();
    type(fixture, 'input[formControlName=name]', 'Kowalski IT');
    type(fixture, 'input[formControlName=nip]', '526-025-02-74');
    type(fixture, 'input[formControlName=street]', 'ul. Prosta 12/4');
    type(fixture, 'input[formControlName=postalCode]', '00-850');
    type(fixture, 'input[formControlName=city]', 'Warszawa');

    query<HTMLButtonElement>(fixture, 'button[type=submit]').click();
    await fixture.whenStable();

    expect(service.save).toHaveBeenCalledWith(
      expect.objectContaining({ nip: '526-025-02-74', bankAccount: null }),
    );
    expect(inputValue(fixture, 'input[formControlName=nip]')).toBe('5260250274');
  });
});
