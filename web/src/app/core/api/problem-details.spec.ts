import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { FormArray, FormControl, FormGroup } from '@angular/forms';
import {
  applyServerErrors,
  ProblemDetails,
  SERVER_ERROR,
  toControlPath,
  toProblemDetails,
} from './problem-details';

describe('toControlPath', () => {
  it.each([
    { field: 'postalCode', path: 'postalCode' },
    { field: 'Email', path: 'email' },
    { field: 'lines[0].name', path: 'lines.0.name' },
    { field: 'Lines[12].UnitNetPrice', path: 'lines.12.unitNetPrice' },
  ])('maps "$field" to "$path"', ({ field, path }) => {
    expect(toControlPath(field)).toBe(path);
  });
});

describe('toProblemDetails', () => {
  it('reads an API problem response', () => {
    const error = new HttpErrorResponse({
      status: HttpStatusCode.BadRequest,
      error: {
        title: 'The company data is invalid.',
        code: 'Company.Invalid',
        errors: { nip: ['Bad checksum.'] },
      },
    });

    expect(toProblemDetails(error)).toEqual({
      title: 'The company data is invalid.',
      status: HttpStatusCode.BadRequest,
      code: 'Company.Invalid',
      errors: { nip: ['Bad checksum.'] },
    });
  });

  it.each([
    {
      name: 'no response (offline)',
      error: new HttpErrorResponse({ status: 0 }),
      title: 'Cannot reach the server',
    },
    {
      name: 'a non-JSON body',
      error: new HttpErrorResponse({ status: HttpStatusCode.BadGateway, error: '<html>' }),
      title: 'Something went wrong',
    },
    {
      name: 'the rate limiter (429 without a body)',
      error: new HttpErrorResponse({ status: HttpStatusCode.TooManyRequests }),
      title: 'Too many attempts',
    },
    { name: 'a non-HTTP error', error: new Error('bug'), title: 'Something went wrong' },
  ])('gives a readable title for $name', ({ error, title }) => {
    expect(toProblemDetails(error).title).toContain(title);
  });

  it('ignores malformed field errors instead of crashing', () => {
    const error = new HttpErrorResponse({
      status: HttpStatusCode.BadRequest,
      error: { title: 'x', errors: { nip: 'not an array', city: ['Required.'] } },
    });

    expect(toProblemDetails(error).errors).toEqual({ city: ['Required.'] });
  });
});

describe('applyServerErrors', () => {
  const problem = (errors: ProblemDetails['errors']): ProblemDetails => ({
    title: 'Invalid data.',
    errors,
  });

  function form(): FormGroup {
    return new FormGroup({
      email: new FormControl(''),
      lines: new FormArray([new FormGroup({ name: new FormControl('') })]),
    });
  }

  it('puts each message on its control, including controls inside lists', () => {
    const target = form();

    const unmatched = applyServerErrors(
      target,
      problem({ Email: ['Taken.'], 'lines[0].name': ['Required.'] }),
    );

    expect(target.get('email')?.getError(SERVER_ERROR)).toBe('Taken.');
    expect(target.get('lines.0.name')?.getError(SERVER_ERROR)).toBe('Required.');
    expect(target.get('email')?.touched).toBe(true);
    expect(unmatched).toEqual([]);
  });

  it('returns messages for fields the form does not have', () => {
    expect(applyServerErrors(form(), problem({ contractorId: ['Choose a contractor.'] }))).toEqual([
      'Choose a contractor.',
    ]);
  });

  it('returns the title when the error is not about fields', () => {
    expect(applyServerErrors(form(), problem({}))).toEqual(['Invalid data.']);
  });

  it('puts an error code on the field it was mapped to', () => {
    const target = form();
    const duplicate: ProblemDetails = {
      title: 'Email taken.',
      code: 'Auth.DuplicateEmail',
      errors: {},
    };

    const unmatched = applyServerErrors(target, duplicate, { 'Auth.DuplicateEmail': 'email' });

    expect(target.get('email')?.getError(SERVER_ERROR)).toBe('Email taken.');
    expect(unmatched).toEqual([]);
  });
});
