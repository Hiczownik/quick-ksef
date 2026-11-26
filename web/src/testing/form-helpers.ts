import { ComponentFixture } from '@angular/core/testing';

/** Finds an element the template must contain; a test fails with a clear message when it's missing. */
export function query<TElement extends Element>(
  fixture: ComponentFixture<unknown>,
  selector: string,
): TElement {
  const root: unknown = fixture.nativeElement;
  if (!(root instanceof HTMLElement)) {
    throw new Error('The fixture has no DOM element.');
  }
  const element = root.querySelector<TElement>(selector);
  if (!element) {
    throw new Error(`No element matches "${selector}".`);
  }
  return element;
}

/** Types into an input the way a user does, so the reactive form sees the change. */
export function type(fixture: ComponentFixture<unknown>, selector: string, value: string): void {
  const input = query<HTMLInputElement>(fixture, selector);
  input.value = value;
  input.dispatchEvent(new Event('input'));
}

export function inputValue(fixture: ComponentFixture<unknown>, selector: string): string {
  return query<HTMLInputElement>(fixture, selector).value;
}

export function textOf(fixture: ComponentFixture<unknown>, selector: string): string {
  return query(fixture, selector).textContent?.trim() ?? '';
}
