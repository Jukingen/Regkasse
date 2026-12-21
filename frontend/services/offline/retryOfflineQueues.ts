import { syncPendingCartMutations } from '@/services/cart/pendingCartMutationQueue';
import { getOfflineOrderManager } from '@/services/offline/offlineOrderManager';
import { printSyncedOfflineReceipts } from '@/services/offline/printSyncedOfflineReceipts';
import { syncPendingPaymentQueue } from '@/services/payment/pendingPaymentQueue';

/** Retry local cart, order, and payment queues without trapping the sale UI. */
export async function retryOfflineQueuesNow(): Promise<void> {
  await syncPendingCartMutations();
  await getOfflineOrderManager().retryPendingAndFailedOrders();
  const paymentResult = await syncPendingPaymentQueue();
  if (paymentResult.processed > 0) {
    try {
      await printSyncedOfflineReceipts();
    } catch {
      // Signed receipts stay reprintable from the receipt list if the printer fails.
    }
  }
}
