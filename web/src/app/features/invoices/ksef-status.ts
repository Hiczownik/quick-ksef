import { KsefStatus } from './invoices.service';

export type KsefTone = 'neutral' | 'progress' | 'success' | 'error';

/** Short labels for the invoice list. */
export const KSEF_LABELS: Readonly<Record<KsefStatus, string>> = {
  NotSent: 'Not sent',
  Sending: 'Sending…',
  Sent: 'Sending…',
  Accepted: 'In KSeF',
  Rejected: 'Rejected',
  SendFailed: 'Not delivered',
};

/** What the status means for the user, on the invoice page. */
export const KSEF_MESSAGES: Readonly<Record<KsefStatus, string>> = {
  NotSent: 'Not sent to KSeF yet.',
  Sending: 'Sending to KSeF…',
  Sent: 'Received by KSeF. Waiting for the KSeF number…',
  Accepted: 'Accepted by KSeF. The invoice legally exists in the national system.',
  Rejected:
    "Rejected by KSeF. A rejected invoice can't be sent again with the same number: fix it with a correction invoice.",
  SendFailed: 'KSeF could not be reached, so nothing was received. You can send the invoice again.',
};

export const KSEF_TONES: Readonly<Record<KsefStatus, KsefTone>> = {
  NotSent: 'neutral',
  Sending: 'progress',
  Sent: 'progress',
  Accepted: 'success',
  Rejected: 'error',
  SendFailed: 'error',
};
