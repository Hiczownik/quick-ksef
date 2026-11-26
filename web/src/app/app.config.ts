import { provideHttpClient, withInterceptors } from '@angular/common/http';
import {
  ApplicationConfig,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import { MatIconRegistry } from '@angular/material/icon';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { routes } from './app.routes';
import { authInterceptor } from './core/auth/auth.interceptor';
import { AuthService } from './core/auth/auth.service';

// Keep imports here small: everything imported in this file is in the bundle loaded before the login page.
export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // Component input binding: route and query parameters arrive as component inputs (e.g. Login.returnUrl).
    provideRouter(routes, withComponentInputBinding()),
    provideHttpClient(withInterceptors([authInterceptor])),
    // index.html loads the "Material Symbols" icon font, not the older "Material Icons" that mat-icon expects.
    provideAppInitializer(() => {
      inject(MatIconRegistry).setDefaultFontSetClass('material-symbols-outlined');
    }),
    // Restores the session from the refresh cookie before the first route is checked,
    // so a page reload doesn't send a logged-in user to the login page.
    provideAppInitializer(async () => {
      await inject(AuthService).refresh();
    }),
  ],
};
