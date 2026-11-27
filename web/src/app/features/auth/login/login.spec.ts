import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { Login } from './login';

describe('Login', () => {
  let fixture: ComponentFixture<Login>;
  let navigateByUrl: ReturnType<typeof vi.spyOn>;
  const auth = {
    login: vi.fn<() => Promise<void>>(),
    startDemo: vi.fn<() => Promise<void>>(),
  };

  beforeEach(async () => {
    auth.login.mockReset().mockResolvedValue(undefined);
    auth.startDemo.mockReset().mockResolvedValue(undefined);
    TestBed.configureTestingModule({
      imports: [Login],
      providers: [provideRouter([]), { provide: AuthService, useValue: auth }],
    });
    navigateByUrl = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    fixture = TestBed.createComponent(Login);
    await fixture.whenStable();
  });

  const element = (): HTMLElement => fixture.nativeElement as HTMLElement;

  async function submit(email: string, password: string): Promise<void> {
    // The selectors match the template; the inputs exist, so the casts can't fail silently.
    const emailInput = element().querySelector('input[type=email]') as HTMLInputElement;
    const passwordInput = element().querySelector('input[type=password]') as HTMLInputElement;
    emailInput.value = email;
    emailInput.dispatchEvent(new Event('input'));
    passwordInput.value = password;
    passwordInput.dispatchEvent(new Event('input'));

    (element().querySelector('button[type=submit]') as HTMLButtonElement).click();
    await fixture.whenStable();
  }

  it.each([
    { returnUrl: '/invoices?page=2', target: '/invoices?page=2' },
    { returnUrl: undefined, target: '/' },
    { returnUrl: 'https://evil.example', target: '/' },
    { returnUrl: '//evil.example', target: '/' },
  ])('after login goes to $target for returnUrl $returnUrl', async ({ returnUrl, target }) => {
    fixture.componentRef.setInput('returnUrl', returnUrl);

    await submit('jan@example.com', 'Correct-horse-1');

    expect(auth.login).toHaveBeenCalledWith({
      email: 'jan@example.com',
      password: 'Correct-horse-1',
    });
    expect(navigateByUrl).toHaveBeenCalledWith(target);
  });

  it('shows the message from the API when login fails', async () => {
    auth.login.mockRejectedValue(
      new HttpErrorResponse({
        status: HttpStatusCode.Unauthorized,
        error: { title: 'Invalid email or password.', code: 'Auth.InvalidCredentials' },
      }),
    );

    await submit('jan@example.com', 'wrong-password');

    expect(element().querySelector('[role=alert]')?.textContent).toContain(
      'Invalid email or password.',
    );
    expect(navigateByUrl).not.toHaveBeenCalled();
  });

  it('does not call the API with an invalid form', async () => {
    await submit('not-an-email', '');

    expect(auth.login).not.toHaveBeenCalled();
  });

  it('starts a demo account and opens the dashboard', async () => {
    (element().querySelector('button.try-demo') as HTMLButtonElement).click();
    await fixture.whenStable();

    expect(auth.startDemo).toHaveBeenCalled();
    expect(navigateByUrl).toHaveBeenCalledWith('/');
  });

  it('says when the demo is not available', async () => {
    auth.startDemo.mockRejectedValue(
      new HttpErrorResponse({
        status: HttpStatusCode.ServiceUnavailable,
        error: { title: "The demo isn't available right now." },
      }),
    );

    (element().querySelector('button.try-demo') as HTMLButtonElement).click();
    await fixture.whenStable();

    expect(element().querySelector('[role=alert]')?.textContent).toContain('demo');
    expect(navigateByUrl).not.toHaveBeenCalled();
  });
});
