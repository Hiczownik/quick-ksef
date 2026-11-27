import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatToolbarModule } from '@angular/material/toolbar';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';

interface NavLink {
  readonly path: string;
  readonly label: string;
  /** Material Symbols icon name. */
  readonly icon: string;
}

const NAV_LINKS: readonly NavLink[] = [
  { path: '/', label: 'Dashboard', icon: 'dashboard' },
  { path: '/invoices', label: 'Invoices', icon: 'receipt_long' },
  { path: '/contractors', label: 'Contractors', icon: 'groups' },
  { path: '/company', label: 'Company', icon: 'storefront' },
];

/** The frame around every page of a logged-in user: top bar with navigation and logout. */
@Component({
  selector: 'app-shell',
  imports: [
    DatePipe,
    RouterOutlet,
    RouterLink,
    RouterLinkActive,
    MatToolbarModule,
    MatButtonModule,
    MatIconModule,
  ],
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Shell {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected readonly user = this.auth.currentUser;
  protected readonly links = NAV_LINKS;

  /** From a demo account: leave it (it's deleted later anyway) and sign up for real. */
  protected async createOwnAccount(): Promise<void> {
    try {
      await this.auth.logout();
    } finally {
      await this.router.navigateByUrl('/register');
    }
  }

  protected async logout(): Promise<void> {
    try {
      await this.auth.logout();
    } finally {
      // The local session is already over (AuthService.logout), so leave the app even if the server call failed.
      await this.router.navigateByUrl('/login');
    }
  }
}
