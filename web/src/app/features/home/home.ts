import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatCardModule } from '@angular/material/card';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';

/** Start page with the steps to a first invoice. */
@Component({
  selector: 'app-home',
  imports: [MatCardModule, RouterLink],
  template: `
    <h1>Welcome, {{ user()?.email }}</h1>
    <mat-card appearance="outlined">
      <mat-card-content>
        <p>Three steps to your first invoice:</p>
        <ol>
          <li>
            Fill in your <a routerLink="/company">company profile</a> (NIP, address, bank account).
          </li>
          <li>
            Add a <a routerLink="/contractors/new">contractor</a>: type their NIP and the rest is
            filled in from the VAT register.
          </li>
          <li>Create an <a routerLink="/invoices/new">invoice</a>, check the PDF and issue it.</li>
        </ol>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    a {
      color: var(--mat-sys-primary);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Home {
  protected readonly user = inject(AuthService).currentUser;
}
