import {
  HttpClient,
  HttpContext,
  HttpErrorResponse,
  HttpStatusCode,
  provideHttpClient,
  withInterceptors,
} from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { settle } from '../../../testing/settle';
import { authInterceptor } from './auth.interceptor';
import { AuthService, SKIP_AUTH } from './auth.service';

const COMPANY = '/api/company';
const UNAUTHORIZED = { status: HttpStatusCode.Unauthorized, statusText: 'Unauthorized' };

describe('authInterceptor', () => {
  let client: HttpClient;
  let http: HttpTestingController;
  let router: Router;
  const auth = {
    accessToken: vi.fn<() => string | null>(),
    refresh: vi.fn<() => Promise<boolean>>(),
  };

  beforeEach(() => {
    auth.accessToken.mockReset().mockReturnValue('old-token');
    auth.refresh.mockReset();

    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: AuthService, useValue: auth },
      ],
    });
    client = TestBed.inject(HttpClient);
    http = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
  });

  afterEach(() => http.verify());

  it('adds the access token to API requests', () => {
    client.get(COMPANY).subscribe();

    expect(http.expectOne(COMPANY).request.headers.get('Authorization')).toBe('Bearer old-token');
  });

  it.each([
    { name: 'another host', url: 'https://example.com/api/data', context: new HttpContext() },
    {
      name: 'a request marked SKIP_AUTH',
      url: '/api/auth/login',
      context: new HttpContext().set(SKIP_AUTH, true),
    },
  ])('does not add the token to $name', ({ url, context }) => {
    client.get(url, { context }).subscribe();

    expect(http.expectOne(url).request.headers.has('Authorization')).toBe(false);
  });

  it('refreshes the token on 401 and repeats the request once', async () => {
    auth.refresh.mockResolvedValue(true);
    const result = firstValueFrom(client.get(COMPANY));

    http.expectOne(COMPANY).flush(null, UNAUTHORIZED);
    auth.accessToken.mockReturnValue('new-token');
    await settle();
    const retry = http.expectOne(COMPANY);
    retry.flush({ name: 'Kowalski IT' });

    expect(retry.request.headers.get('Authorization')).toBe('Bearer new-token');
    expect(await result).toEqual({ name: 'Kowalski IT' });
  });

  it('does not loop when the repeated request is rejected too', async () => {
    auth.refresh.mockResolvedValue(true);
    const result = firstValueFrom(client.get(COMPANY));

    http.expectOne(COMPANY).flush(null, UNAUTHORIZED);
    await settle();
    http.expectOne(COMPANY).flush(null, UNAUTHORIZED);

    await expect(result).rejects.toBeInstanceOf(HttpErrorResponse);
    expect(auth.refresh).toHaveBeenCalledTimes(1);
  });

  it('sends the user to the login page when the session cannot be refreshed', async () => {
    auth.refresh.mockResolvedValue(false);
    const navigate = vi.spyOn(router, 'navigate').mockResolvedValue(true);
    const result = firstValueFrom(client.get(COMPANY));

    http.expectOne(COMPANY).flush(null, UNAUTHORIZED);

    await expect(result).rejects.toBeInstanceOf(HttpErrorResponse);
    expect(navigate).toHaveBeenCalledWith(['/login'], expect.anything());
  });

  it('passes other errors through without refreshing', async () => {
    const result = firstValueFrom(client.get(COMPANY));

    http
      .expectOne(COMPANY)
      .flush(null, { status: HttpStatusCode.NotFound, statusText: 'Not Found' });

    await expect(result).rejects.toMatchObject({ status: HttpStatusCode.NotFound });
    expect(auth.refresh).not.toHaveBeenCalled();
  });
});
