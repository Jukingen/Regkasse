import { storage } from './storage';
import { cartService } from '../services/api/cartService';

type StoredCartState = {
  state?: {
    cartsByTable?: Record<string, { cartId?: string }>;
  };
};

async function readStoredCartId(tableNumber: number): Promise<string | null> {
  try {
    const parsed = await storage.getJson<StoredCartState>('cart-storage');
    const cartId = parsed?.state?.cartsByTable?.[String(tableNumber)]?.cartId;
    return typeof cartId === 'string' && cartId.trim() ? cartId.trim() : null;
  } catch {
    return null;
  }
}

/**
 * Resolve the table cart id for payment.
 * Offline, GET /pos/cart/current fails; the last known local cart id is enough
 * because the payment payload already carries the cart lines.
 */
export async function resolvePaymentCartId(
  tableNumber: number,
  localCartId?: string | null
): Promise<string> {
  try {
    const cart = await cartService.getCurrentCart(tableNumber);
    if (cart?.cartId) {
      return cart.cartId;
    }
  } catch {
    // Fall through to the persisted cart snapshot.
  }

  const fallback =
    (typeof localCartId === 'string' && localCartId.trim() ? localCartId.trim() : null) ??
    (await readStoredCartId(tableNumber));
  if (fallback) {
    return fallback;
  }

  return `offline-table-${tableNumber}`;
}
