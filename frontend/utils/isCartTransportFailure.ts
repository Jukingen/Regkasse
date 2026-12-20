import { isPaymentTransportFailure } from './isPaymentTransportFailure';
import { isAxiosNetworkError } from '../services/api/axiosReliability';

/** True when a cart API call failed because the POS cannot reach the server. */
export function isCartTransportFailure(error: unknown): boolean {
  if (isAxiosNetworkError(error) || isPaymentTransportFailure(error)) {
    return true;
  }
  const message = error instanceof Error ? error.message : String(error ?? '');
  return /network error|failed to fetch|err_network|sepet getirilemedi/i.test(message);
}
