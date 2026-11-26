import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { AbstractControl, FormGroup } from '@angular/forms';

/** An RFC 9457 error response from the API, with the "code" extension and field errors for 400s. */
export interface ProblemDetails {
  readonly title: string;
  readonly status?: number;
  readonly code?: string;
  readonly errors: Readonly<Record<string, readonly string[]>>;
}

/** The validation error key a form control gets for a message from the server. */
export const SERVER_ERROR = 'server';

const FALLBACK_TITLE = 'Something went wrong. Please try again.';
const OFFLINE_TITLE = 'Cannot reach the server. Check your connection and try again.';

/** Messages for responses that come without a problem body, e.g. from the rate limiter. */
const TITLE_BY_STATUS: Readonly<Partial<Record<number, string>>> = {
  [HttpStatusCode.TooManyRequests]: 'Too many attempts. Wait a minute and try again.',
  [HttpStatusCode.ServiceUnavailable]: 'The service is temporarily unavailable. Try again later.',
};

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === 'object' && value !== null;

const isStringArray = (value: unknown): value is string[] =>
  Array.isArray(value) && value.every((item) => typeof item === 'string');

function readErrors(value: unknown): Record<string, readonly string[]> {
  if (!isRecord(value)) {
    return {};
  }
  return Object.fromEntries(
    Object.entries(value).filter((entry): entry is [string, string[]] => isStringArray(entry[1])),
  );
}

/**
 * Reads an error from HttpClient into a ProblemDetails. The response body is checked field by field,
 * because an error can come from anywhere (a proxy, a network failure), not only from our API.
 */
export function toProblemDetails(error: unknown): ProblemDetails {
  if (!(error instanceof HttpErrorResponse)) {
    return { title: FALLBACK_TITLE, errors: {} };
  }
  // Status 0 is what the browser reports when no response arrived at all.
  if (!error.status) {
    return { title: OFFLINE_TITLE, status: error.status, errors: {} };
  }

  const fallbackTitle = TITLE_BY_STATUS[error.status] ?? FALLBACK_TITLE;
  const body: unknown = error.error;
  if (!isRecord(body)) {
    return { title: fallbackTitle, status: error.status, errors: {} };
  }

  return {
    title: typeof body['title'] === 'string' ? body['title'] : fallbackTitle,
    status: error.status,
    code: typeof body['code'] === 'string' ? body['code'] : undefined,
    errors: readErrors(body['errors']),
  };
}

/**
 * Turns an API field name into a form control path.
 * Our own errors use camelCase ("postalCode"), but ASP.NET's automatic model validation uses the
 * C# property name ("Email"), and list items come as "lines[0].name" while Angular expects "lines.0.name".
 */
export function toControlPath(field: string): string {
  // "[0]" index brackets become ".0" segments: "lines[0].name" → "lines.0.name"; "name" is unchanged.
  // https://regex101.com/?flavor=javascript&regex=%5C%5B(%5Cd%2B)%5C%5D&flags=g&testString=lines%5B0%5D.name%0Aname
  const dotted = field.replace(/\[(\d+)\]/g, '.$1');
  return dotted
    .split('.')
    .map((segment) => segment.charAt(0).toLowerCase() + segment.slice(1))
    .join('.');
}

function showOnControl(control: AbstractControl, message: string): void {
  control.setErrors({ ...control.errors, [SERVER_ERROR]: message });
  control.markAsTouched();
}

/**
 * Shows the API's field errors on the matching form controls (as the "server" error) and returns
 * the messages that don't belong to any control, to show above the form.
 *
 * @param fieldByCode Errors that concern one field but come without field details, e.g. a 409
 *   "Contractor.DuplicateNip" → "nip", so the message appears under that field.
 */
export function applyServerErrors(
  form: FormGroup,
  problem: ProblemDetails,
  fieldByCode: Readonly<Record<string, string>> = {},
): readonly string[] {
  const codeField = problem.code ? fieldByCode[problem.code] : undefined;
  const codeControl = codeField ? form.get(codeField) : null;
  if (codeControl) {
    showOnControl(codeControl, problem.title);
    return [];
  }

  const unmatched = Object.entries(problem.errors).flatMap(([field, messages]) => {
    const control: AbstractControl | null = form.get(toControlPath(field));
    if (!control) {
      return messages;
    }
    showOnControl(control, messages.join(' '));
    return [];
  });

  const hasFieldErrors = Object.keys(problem.errors).length;
  return hasFieldErrors ? unmatched : [problem.title];
}
