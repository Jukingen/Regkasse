import { storage } from '../../utils/storage';
import { receiptPrinter } from '../receiptPrinter';
import { getAllQueueEntries } from '../payment/pendingPaymentQueue';

const PRINTED_IDS_KEY = '@regkasse/printed_synced_offline_receipts_v1';
const MAX_STORED_IDS = 200;

async function loadPrintedIds(): Promise<Set<string>> {
  const raw = await storage.getItem(PRINTED_IDS_KEY);
  if (!raw) return new Set();
  try {
    const parsed = JSON.parse(raw) as unknown;
    if (!Array.isArray(parsed)) return new Set();
    return new Set(parsed.filter((id): id is string => typeof id === 'string' && id.trim() !== ''));
  } catch {
    return new Set();
  }
}

async function savePrintedIds(ids: Set<string>): Promise<void> {
  const list = [...ids].slice(-MAX_STORED_IDS);
  await storage.setItem(PRINTED_IDS_KEY, JSON.stringify(list));
}

/**
 * After reconnect replay, print each newly signed fiscal receipt (with RKSV QR).
 * Skips ids already printed in this browser/device store.
 */
export async function printSyncedOfflineReceipts(): Promise<{ printed: number; failed: number }> {
  const entries = await getAllQueueEntries();
  const printedIds = await loadPrintedIds();
  let printed = 0;
  let failed = 0;

  for (const entry of entries) {
    const paymentId = entry.syncedPaymentId?.trim();
    if (entry.status !== 'Synced' || !paymentId || printedIds.has(paymentId)) {
      continue;
    }
    try {
      await receiptPrinter.print(paymentId);
      printedIds.add(paymentId);
      printed += 1;
    } catch {
      failed += 1;
    }
  }

  if (printed > 0) {
    await savePrintedIds(printedIds);
  }
  return { printed, failed };
}
