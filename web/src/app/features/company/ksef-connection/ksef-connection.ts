import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Notifier } from '../../../shared/notifier';
import { applyServerErrors, toProblemDetails } from '../../../core/api/problem-details';
import { errorMessage } from '../../../shared/forms/error-message';
import { randomTestNip } from '../../../shared/forms/polish-validators';
import { CompanyService, KsefConnection } from '../company.service';

/**
 * The company's connection to KSeF. In production the user pastes a KSeF token generated in the
 * Ministry's app; on the TEST environment the API can create one itself.
 */
@Component({
  selector: 'app-ksef-connection',
  imports: [
    DatePipe,
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatProgressBarModule,
  ],
  templateUrl: './ksef-connection.html',
  styleUrl: './ksef-connection.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class KsefConnectionCard implements OnInit {
  private readonly companies = inject(CompanyService);
  private readonly notifier = inject(Notifier);

  protected readonly errorMessage = errorMessage;
  protected readonly connection = signal<KsefConnection | null>(null);
  protected readonly busy = signal(false);
  protected readonly errors = signal<readonly string[]>([]);
  /** A suggestion for the shared TEST environment, where real NIPs shouldn't be used. */
  protected readonly testNip = randomTestNip();

  protected readonly form = inject(NonNullableFormBuilder).group({
    token: ['', Validators.required],
  });

  async ngOnInit(): Promise<void> {
    await this.run(() => this.companies.getKsefConnection());
  }

  protected async createTestToken(): Promise<void> {
    await this.run(
      () => this.companies.createKsefTestToken(),
      'Connected to the KSeF TEST environment.',
    );
  }

  protected async saveToken(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const saved = await this.run(
      () => this.companies.connectKsef(this.form.getRawValue().token.trim()),
      'KSeF token saved.',
    );
    if (saved) {
      this.form.reset();
    }
  }

  protected async disconnect(): Promise<void> {
    await this.run(() => this.companies.disconnectKsef(), 'Disconnected from KSeF.');
  }

  /** Runs one API call, shows its result or its errors. Resolves to true when it succeeded. */
  private async run(
    call: () => Promise<KsefConnection>,
    successMessage?: string,
  ): Promise<boolean> {
    this.busy.set(true);
    this.errors.set([]);
    try {
      this.connection.set(await call());
      if (successMessage) {
        this.notifier.show(successMessage);
      }
      return true;
    } catch (error) {
      this.errors.set(applyServerErrors(this.form, toProblemDetails(error)));
      return false;
    } finally {
      this.busy.set(false);
    }
  }
}
