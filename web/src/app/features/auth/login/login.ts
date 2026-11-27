import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Router, RouterLink } from '@angular/router';
import { applyServerErrors, toProblemDetails } from '../../../core/api/problem-details';
import { AuthService } from '../../../core/auth/auth.service';

const HOME = '/';

@Component({
  selector: 'app-login',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatProgressBarModule,
  ],
  templateUrl: './login.html',
  styleUrl: '../auth-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Login {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  /** Where to go after logging in; bound from the ?returnUrl= query parameter. */
  readonly returnUrl = input<string>();

  protected readonly submitting = signal(false);
  protected readonly startingDemo = signal(false);
  protected readonly errors = signal<readonly string[]>([]);

  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', Validators.required],
  });

  protected async submit(): Promise<void> {
    if (this.form.invalid || this.submitting()) {
      this.form.markAllAsTouched();
      return;
    }

    this.submitting.set(true);
    this.errors.set([]);
    try {
      await this.auth.login(this.form.getRawValue());
      await this.router.navigateByUrl(this.safeReturnUrl());
    } catch (error) {
      this.errors.set(applyServerErrors(this.form, toProblemDetails(error)));
    } finally {
      this.submitting.set(false);
    }
  }

  /** For visitors who just want to look around: no sign-up, a private account with sample data. */
  protected async startDemo(): Promise<void> {
    if (this.startingDemo()) {
      return;
    }
    this.startingDemo.set(true);
    this.errors.set([]);
    try {
      await this.auth.startDemo();
      await this.router.navigateByUrl(HOME);
    } catch (error) {
      this.errors.set([toProblemDetails(error).title]);
    } finally {
      this.startingDemo.set(false);
    }
  }

  /** Only paths inside this app: "?returnUrl=https://evil.example" must not send the user to another site. */
  private safeReturnUrl(): string {
    const url = this.returnUrl();
    const isLocalPath = !!url && url.startsWith('/') && !url.startsWith('//');
    return isLocalPath ? url : HOME;
  }
}
