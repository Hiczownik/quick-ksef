import { HttpStatusCode, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { settle } from '../../../testing/settle';
import { AuthService, CurrentUser } from './auth.service';

const LOGIN = '/api/auth/login';
const REFRESH = '/api/auth/refresh';
const LOGOUT = '/api/auth/logout';
const ME = '/api/auth/me';
const DEMO = '/api/auth/demo';

const USER: CurrentUser = {
  id: '0195f3a2-0000-7000-8000-000000000001',
  email: 'jan@example.com',
  isDemo: false,
  demoExpiresAt: null,
};
const tokenResponse = (accessToken: string): object => ({
  accessToken,
  expiresAt: '2026-11-25T12:15:00Z',
});

describe('AuthService', () => {
  let auth: AuthService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    auth = TestBed.inject(AuthService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function logIn(): Promise<void> {
    const login = auth.login({ email: USER.email, password: 'Correct-horse-1' });
    http.expectOne(LOGIN).flush(tokenResponse('token-1'));
    await settle();
    http.expectOne(ME).flush(USER);
    await login;
  }

  it('keeps the access token in memory and loads the user after login', async () => {
    await logIn();

    expect(auth.accessToken()).toBe('token-1');
    expect(auth.currentUser()).toEqual(USER);
    expect(auth.isLoggedIn()).toBe(true);
  });

  it('starts a demo account and loads it as the current user', async () => {
    const demoUser: CurrentUser = {
      ...USER,
      email: 'demo-1@demo.quickksef.invalid',
      isDemo: true,
      demoExpiresAt: '2026-11-28T12:00:00Z',
    };

    const demo = auth.startDemo();
    const request = http.expectOne(DEMO);
    expect(request.request.method).toBe('POST');
    request.flush(tokenResponse('demo-token'));
    await settle();
    http.expectOne(ME).flush(demoUser);
    await demo;

    expect(auth.accessToken()).toBe('demo-token');
    expect(auth.currentUser()?.isDemo).toBe(true);
  });

  it('sends one refresh request for callers at the same moment', async () => {
    // Two requests would send the same refresh cookie twice; the server treats that as a stolen token.
    const first = auth.refresh();
    const second = auth.refresh();

    http.expectOne(REFRESH).flush(tokenResponse('token-2'));
    await settle();
    http.expectOne(ME).flush(USER);

    expect(await Promise.all([first, second])).toEqual([true, true]);
    expect(auth.accessToken()).toBe('token-2');
  });

  it('allows a new refresh after the previous one finished', async () => {
    const first = auth.refresh();
    http
      .expectOne(REFRESH)
      .flush(null, { status: HttpStatusCode.Unauthorized, statusText: 'Unauthorized' });
    await first;

    const second = auth.refresh();
    http
      .expectOne(REFRESH)
      .flush(null, { status: HttpStatusCode.Unauthorized, statusText: 'Unauthorized' });

    expect(await second).toBe(false);
  });

  it('ends the session when the refresh cookie is not valid', async () => {
    await logIn();

    const refreshed = auth.refresh();
    http
      .expectOne(REFRESH)
      .flush(null, { status: HttpStatusCode.Unauthorized, statusText: 'Unauthorized' });

    expect(await refreshed).toBe(false);
    expect(auth.isLoggedIn()).toBe(false);
    expect(auth.accessToken()).toBeNull();
  });

  it('ends the local session even when the logout request fails', async () => {
    await logIn();

    const logout = auth.logout();
    http
      .expectOne(LOGOUT)
      .flush(null, { status: HttpStatusCode.InternalServerError, statusText: 'Server Error' });

    await expect(logout).rejects.toThrow();
    expect(auth.isLoggedIn()).toBe(false);
    expect(auth.accessToken()).toBeNull();
  });
});
