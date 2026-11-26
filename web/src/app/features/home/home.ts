import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatCardModule } from '@angular/material/card';
import { AuthService } from '../../core/auth/auth.service';

/** Start page. The steps become links as the company, contractor and invoice pages are added. */
@Component({
  selector: 'app-home',
  imports: [MatCardModule],
  template: `
    <h1>Welcome, {{ user()?.email }}</h1>
    <mat-card appearance="outlined">
      <mat-card-content>
        <p>Three steps to your first invoice:</p>
        <ol>
          <li>Fill in your company profile (NIP, address, bank account).</li>
          <li>Add a contractor: type their NIP and the rest is filled in from the VAT register.</li>
          <li>Create an invoice, check the PDF and issue it.</li>
        </ol>
      </mat-card-content>
    </mat-card>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Home {
  protected readonly user = inject(AuthService).currentUser;
}
