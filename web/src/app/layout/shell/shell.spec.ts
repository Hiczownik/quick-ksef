import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { AuthService, CurrentUser } from '../../core/auth/auth.service';
import { Shell } from './shell';

const REAL_USER: CurrentUser = {
  id: 'user-id',
  email: 'jan@example.com',
  isDemo: false,
  demoExpiresAt: null,
};

const DEMO_USER: CurrentUser = {
  id: 'demo-id',
  email: 'demo-1@demo.quickksef.invalid',
  isDemo: true,
  demoExpiresAt: '2026-11-28T12:00:00Z',
};

describe('Shell', () => {
  let fixture: ComponentFixture<Shell>;
  const user = signal<CurrentUser | null>(null);
  const auth = { currentUser: user.asReadonly(), logout: vi.fn<() => Promise<void>>() };

  async function render(current: CurrentUser): Promise<HTMLElement> {
    user.set(current);
    auth.logout.mockReset().mockResolvedValue(undefined);
    TestBed.configureTestingModule({
      imports: [Shell],
      providers: [provideRouter([]), { provide: AuthService, useValue: auth }],
    });
    fixture = TestBed.createComponent(Shell);
    await fixture.whenStable();
    return fixture.nativeElement as HTMLElement;
  }

  it('shows a real user their email and no demo banner', async () => {
    const element = await render(REAL_USER);

    expect(element.querySelector('.user')?.textContent?.trim()).toBe(REAL_USER.email);
    expect(element.querySelector('.demo-banner')).toBeNull();
  });

  it('tells a demo user it is a demo and when it ends, instead of the generated address', async () => {
    const element = await render(DEMO_USER);

    expect(element.querySelector('.user')?.textContent?.trim()).toBe('Demo account');
    expect(element.querySelector('.demo-banner')?.textContent).toContain('deleted');
  });

  it('leaves the demo to create a real account', async () => {
    const element = await render(DEMO_USER);
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);

    (element.querySelector('.demo-banner button') as HTMLButtonElement).click();
    await fixture.whenStable();

    expect(auth.logout).toHaveBeenCalled();
    expect(navigate).toHaveBeenCalledWith('/register');
  });
});
