import { HttpClient, HttpContext, HttpContextToken, HttpErrorResponse } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export interface CurrentUser {
  readonly id: string;
  readonly email: string;
  /** A "Try the demo" account: sample data, deleted at `demoExpiresAt`. */
  readonly isDemo: boolean;
  readonly demoExpiresAt: string | null;
}

export interface Credentials {
  readonly email: string;
  readonly password: string;
}

interface AccessTokenResponse {
  readonly accessToken: string;
  readonly expiresAt: string;
}

/**
 * Marks a request the auth interceptor must leave alone: no access token, no refresh-and-retry on 401.
 * Login answers 401 for a wrong password; refreshing and retrying it would make no sense.
 */
export const SKIP_AUTH = new HttpContextToken<boolean>(() => false);

const AUTH_API = '/api/auth';
const skipAuth = (): { context: HttpContext } => ({
  context: new HttpContext().set(SKIP_AUTH, true),
});

/**
 * Keeps the session. The access token lives only in memory (a signal), never in localStorage,
 * where any injected script could read it. After a page reload the session is restored with the
 * refresh token, an HttpOnly cookie that JavaScript can't read at all.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly token = signal<string | null>(null);
  private readonly user = signal<CurrentUser | null>(null);
  private refreshInFlight: Promise<boolean> | null = null;

  readonly currentUser = this.user.asReadonly();
  readonly isLoggedIn = computed(() => !!this.user());

  accessToken(): string | null {
    return this.token();
  }

  async register(credentials: Credentials): Promise<void> {
    await firstValueFrom(this.http.post(`${AUTH_API}/register`, credentials, skipAuth()));
  }

  async login(credentials: Credentials): Promise<void> {
    const response = await firstValueFrom(
      this.http.post<AccessTokenResponse>(`${AUTH_API}/login`, credentials, skipAuth()),
    );
    await this.startSession(response);
  }

  /** "Try the demo": a fresh private account with a year of sample invoices, logged in at once. */
  async startDemo(): Promise<void> {
    const response = await firstValueFrom(
      this.http.post<AccessTokenResponse>(`${AUTH_API}/demo`, null, skipAuth()),
    );
    await this.startSession(response);
  }

  /**
   * Gets a new access token with the refresh cookie. Resolves to false when there is no valid session.
   *
   * Callers at the same moment share one request. The server rotates the refresh token on every use and
   * treats reuse of an old one as theft (it then ends all sessions), so two parallel refreshes would log
   * the user out.
   */
  refresh(): Promise<boolean> {
    this.refreshInFlight ??= this.refreshOnce();
    return this.refreshInFlight;
  }

  async logout(): Promise<void> {
    try {
      await firstValueFrom(this.http.post(`${AUTH_API}/logout`, null, skipAuth()));
    } finally {
      // The local session ends even if the server can't be reached.
      this.endSession();
    }
  }

  private async refreshOnce(): Promise<boolean> {
    try {
      const response = await firstValueFrom(
        this.http.post<AccessTokenResponse>(`${AUTH_API}/refresh`, null, skipAuth()),
      );
      await this.startSession(response);
      return true;
    } catch (error) {
      if (!(error instanceof HttpErrorResponse)) {
        throw error;
      }
      // An HTTP error here means "no valid session" (no cookie, expired or revoked): the user must log in.
      this.endSession();
      return false;
    } finally {
      this.refreshInFlight = null;
    }
  }

  private async startSession(response: AccessTokenResponse): Promise<void> {
    this.token.set(response.accessToken);
    this.user.set(await firstValueFrom(this.http.get<CurrentUser>(`${AUTH_API}/me`)));
  }

  private endSession(): void {
    this.token.set(null);
    this.user.set(null);
  }
}
