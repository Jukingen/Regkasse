import { syncPendingCartMutations } from '@/services/cart/pendingCartMutationQueue';
import { getOfflineOrderManager } from '@/services/offline/offlineOrderManager';
import { syncPendingPaymentQueue } from '@/services/payment/pendingPaymentQueue';

/** Retry local cart, order, and payment queues without trapping the sale UI. */
export async function retryOfflineQueuesNow(): Promise<void> {
  await syncPendingCartMutations();
  await getOfflineOrderManager().retryPendingAndFailedOrders();
  await syncPendingPaymentQueue();
}
