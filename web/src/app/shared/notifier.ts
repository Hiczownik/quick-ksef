import { inject, Injectable } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';

/** How long confirmations like "Saved." stay on screen. */
const NOTICE_DURATION_MS = 3000;

/**
 * Short confirmations at the bottom of the screen. A wrapper instead of configuring MatSnackBar in
 * app.config: importing the snack bar there put ~160 kB into the bundle every visitor downloads first,
 * even on the login page. Used only by lazy-loaded pages, the code now loads with them.
 */
@Injectable({ providedIn: 'root' })
export class Notifier {
  private readonly snackBar = inject(MatSnackBar);

  show(message: string): void {
    this.snackBar.open(message, undefined, { duration: NOTICE_DURATION_MS });
  }
}
