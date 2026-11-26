/**
 * Lets pending promise continuations run. A service method that awaits one HTTP call before sending
 * the next only sends that next request after this, so a test can expect it.
 */
export const settle = (): Promise<void> => new Promise((resolve) => setTimeout(resolve));
