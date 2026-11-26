import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, input, OnInit, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSnackBar } from '@angular/material/snack-bar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router, RouterLink } from '@angular/router';
import { applyServerErrors, toProblemDetails } from '../../../core/api/problem-details';
import { errorMessage } from '../../../shared/forms/error-message';
import { nipValidator, postalCodeValidator } from '../../../shared/forms/polish-validators';
import { ContractorsService, VatStatus, VatSubject } from '../contractors.service';

/** Same limits as the backend's ContractorDetails and Address. */
const NAME_MAX_LENGTH = 256;
const STREET_MAX_LENGTH = 200;
const CITY_MAX_LENGTH = 100;

const LIST_URL = '/contractors';

/** API errors that belong to one field although they come without field details. */
const FIELD_BY_ERROR_CODE = { 'Contractor.DuplicateNip': 'nip' } as const;

export const LookupTone = { Success: 'success', Warning: 'warning', Info: 'info' } as const;
export type LookupTone = (typeof LookupTone)[keyof typeof LookupTone];

export interface LookupMessage {
  readonly tone: LookupTone;
  readonly text: string;
}

const STATUS_MESSAGES: Readonly<Record<VatStatus, LookupMessage>> = {
  Active: { tone: LookupTone.Success, text: 'Filled in from the VAT register. Active VAT payer.' },
  Exempt: {
    tone: LookupTone.Warning,
    text: 'Filled in from the VAT register. This business is exempt from VAT.',
  },
  Other: {
    tone: LookupTone.Warning,
    text: 'Filled in from the VAT register, but its VAT status is unusual. Check it before invoicing.',
  },
};

const ADDRESS_NOT_SPLIT: LookupMessage = {
  tone: LookupTone.Warning,
  text: 'The register gave the address in an unusual format. Check the street, postal code and city.',
};

const NOT_FOUND: LookupMessage = {
  tone: LookupTone.Info,
  text: 'This NIP is not in the VAT register. Fill in the data by hand.',
};

/** Add or edit a contractor. With an id in the route it edits, without one it creates. */
@Component({
  selector: 'app-contractor-form',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatProgressBarModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
  ],
  templateUrl: './contractor-form.html',
  styleUrl: './contractor-form.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ContractorForm implements OnInit {
  private readonly contractors = inject(ContractorsService);
  private readonly router = inject(Router);
  private readonly snackBar = inject(MatSnackBar);

  /** From the route (contractors/:id); undefined on contractors/new. */
  readonly id = input<string>();

  protected readonly errorMessage = errorMessage;
  protected readonly loading = signal(false);
  protected readonly saving = signal(false);
  protected readonly lookingUp = signal(false);
  protected readonly lookupMessage = signal<LookupMessage | null>(null);
  protected readonly errors = signal<readonly string[]>([]);

  protected readonly form = inject(NonNullableFormBuilder).group({
    nip: ['', [Validators.required, nipValidator]],
    name: ['', [Validators.required, Validators.maxLength(NAME_MAX_LENGTH)]],
    street: ['', [Validators.required, Validators.maxLength(STREET_MAX_LENGTH)]],
    postalCode: ['', [Validators.required, postalCodeValidator]],
    city: ['', [Validators.required, Validators.maxLength(CITY_MAX_LENGTH)]],
  });

  async ngOnInit(): Promise<void> {
    const id = this.id();
    if (!id) {
      return;
    }

    this.loading.set(true);
    try {
      const { nip, name, street, postalCode, city } = await this.contractors.get(id);
      this.form.setValue({ nip, name, street, postalCode, city });
    } catch (error) {
      this.errors.set([toProblemDetails(error).title]);
      this.form.disable();
    } finally {
      this.loading.set(false);
    }
  }

  /** Fills the form from the VAT register by NIP. The user checks the data and saves it. */
  protected async lookup(): Promise<void> {
    const nip = this.form.controls.nip;
    if (nip.invalid || this.lookingUp()) {
      nip.markAsTouched();
      return;
    }

    this.lookingUp.set(true);
    this.lookupMessage.set(null);
    this.errors.set([]);
    try {
      const subject = await this.contractors.lookup(nip.value);
      this.fillFrom(subject);
    } catch (error) {
      if (error instanceof HttpErrorResponse && error.status === HttpStatusCode.NotFound) {
        this.lookupMessage.set(NOT_FOUND);
      } else {
        this.errors.set(applyServerErrors(this.form, toProblemDetails(error)));
      }
    } finally {
      this.lookingUp.set(false);
    }
  }

  protected async save(): Promise<void> {
    if (this.form.invalid || this.saving()) {
      this.form.markAllAsTouched();
      return;
    }

    this.saving.set(true);
    this.errors.set([]);
    const id = this.id();
    try {
      const value = this.form.getRawValue();
      const saved = id
        ? await this.contractors.update(id, value)
        : await this.contractors.create(value);
      this.snackBar.open(`${saved.name} saved.`);
      await this.router.navigateByUrl(LIST_URL);
    } catch (error) {
      this.errors.set(applyServerErrors(this.form, toProblemDetails(error), FIELD_BY_ERROR_CODE));
    } finally {
      this.saving.set(false);
    }
  }

  private fillFrom(subject: VatSubject): void {
    this.form.patchValue({
      nip: subject.nip,
      name: subject.name,
      street: subject.street ?? '',
      postalCode: subject.postalCode ?? '',
      city: subject.city ?? '',
    });
    this.form.markAllAsTouched();

    const addressSplit = !!subject.postalCode && !!subject.city;
    this.lookupMessage.set(addressSplit ? STATUS_MESSAGES[subject.status] : ADDRESS_NOT_SPLIT);
  }
}
