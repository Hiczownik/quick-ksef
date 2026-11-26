import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Notifier } from '../../shared/notifier';
import { applyServerErrors, toProblemDetails } from '../../core/api/problem-details';
import { errorMessage } from '../../shared/forms/error-message';
import {
  bankAccountValidator,
  nipValidator,
  postalCodeValidator,
} from '../../shared/forms/polish-validators';
import { Company, CompanyService } from './company.service';
import { KsefConnectionCard } from './ksef-connection/ksef-connection';

/** Same limits as the backend's CompanyDetails and Address. */
const NAME_MAX_LENGTH = 256;
const STREET_MAX_LENGTH = 200;
const CITY_MAX_LENGTH = 100;

/** The seller data printed on every invoice. Created on the first save, updated afterwards. */
@Component({
  selector: 'app-company-page',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatProgressBarModule,
    KsefConnectionCard,
  ],
  templateUrl: './company-page.html',
  styleUrl: './company-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CompanyPage implements OnInit {
  private readonly companies = inject(CompanyService);
  private readonly notifier = inject(Notifier);

  protected readonly errorMessage = errorMessage;
  protected readonly loading = signal(true);
  protected readonly saving = signal(false);
  /** False until the profile is saved for the first time: invoices can't be created before that. */
  protected readonly exists = signal(false);
  protected readonly errors = signal<readonly string[]>([]);

  protected readonly form = inject(NonNullableFormBuilder).group({
    name: ['', [Validators.required, Validators.maxLength(NAME_MAX_LENGTH)]],
    nip: ['', [Validators.required, nipValidator]],
    street: ['', [Validators.required, Validators.maxLength(STREET_MAX_LENGTH)]],
    postalCode: ['', [Validators.required, postalCodeValidator]],
    city: ['', [Validators.required, Validators.maxLength(CITY_MAX_LENGTH)]],
    bankAccount: ['', bankAccountValidator],
  });

  async ngOnInit(): Promise<void> {
    try {
      const company = await this.companies.get();
      if (company) {
        this.show(company);
      }
    } catch (error) {
      this.errors.set([toProblemDetails(error).title]);
    } finally {
      this.loading.set(false);
    }
  }

  protected async save(): Promise<void> {
    if (this.form.invalid || this.saving()) {
      this.form.markAllAsTouched();
      return;
    }

    this.saving.set(true);
    this.errors.set([]);
    try {
      const value = this.form.getRawValue();
      const saved = await this.companies.save({
        ...value,
        bankAccount: value.bankAccount.trim() || null,
      });
      this.show(saved);
      this.notifier.show('Company profile saved.');
    } catch (error) {
      this.errors.set(applyServerErrors(this.form, toProblemDetails(error)));
    } finally {
      this.saving.set(false);
    }
  }

  /** Shows the values as the API stored them (normalized: "5260250274", not "526-025-02-74"). */
  private show(company: Company): void {
    this.form.setValue({
      name: company.name,
      nip: company.nip,
      street: company.street,
      postalCode: company.postalCode,
      city: company.city,
      bankAccount: company.bankAccount ?? '',
    });
    this.form.markAsPristine();
    this.exists.set(true);
  }
}
