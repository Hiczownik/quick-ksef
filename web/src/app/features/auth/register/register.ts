import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Router, RouterLink } from '@angular/router';
import { applyServerErrors, toProblemDetails } from '../../../core/api/problem-details';
import { AuthService } from '../../../core/auth/auth.service';

/** Same rule as the API (Identity options in Infrastructure), so the form catches it before sending. */
export const PASSWORD_MIN_LENGTH = 10;

@Component({
  selector: 'app-register',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatProgressBarModule,
  ],
  templateUrl: './register.html',
  styleUrl: '../auth-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Register {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected readonly passwordMinLength = PASSWORD_MIN_LENGTH;
  protected readonly submitting = signal(false);
  protected readonly errors = signal<readonly string[]>([]);

  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.minLength(PASSWORD_MIN_LENGTH)]],
  });

  protected async submit(): Promise<void> {
    if (this.form.invalid || this.submitting()) {
      this.form.markAllAsTouched();
      return;
    }

    this.submitting.set(true);
    this.errors.set([]);
    try {
      const credentials = this.form.getRawValue();
      await this.auth.register(credentials);
      // Straight in after registering: asking to log in with what was just typed is pointless friction.
      await this.auth.login(credentials);
      await this.router.navigateByUrl('/');
    } catch (error) {
      this.errors.set(applyServerErrors(this.form, toProblemDetails(error)));
    } finally {
      this.submitting.set(false);
    }
  }
}
