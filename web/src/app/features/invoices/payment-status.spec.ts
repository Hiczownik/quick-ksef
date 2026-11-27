import { InvoiceStatus } from './invoices.service';
import { PaymentState, paymentStateOf } from './payment-status';

const TODAY = '2026-11-27';
const YESTERDAY = '2026-11-26';
const PAID_ON = '2026-11-20';

describe('paymentStateOf', () => {
  it('is nothing for a draft: it is not an invoice yet', () => {
    expect(
      paymentStateOf({ status: InvoiceStatus.Draft, paidOn: null, dueDate: YESTERDAY }, TODAY),
    ).toBeNull();
  });

  it.each([
    { dueDate: TODAY, paidOn: null, state: PaymentState.Unpaid }, // due today: still on time
    { dueDate: YESTERDAY, paidOn: null, state: PaymentState.Overdue },
    { dueDate: YESTERDAY, paidOn: PAID_ON, state: PaymentState.Paid }, // paid: never overdue
  ])('due $dueDate, paid $paidOn → $state', ({ dueDate, paidOn, state }) => {
    expect(paymentStateOf({ status: InvoiceStatus.Issued, paidOn, dueDate }, TODAY)).toBe(state);
  });
});
