import { storage } from '../../utils/storage';
import type { PosCompanyInfo } from '../api/companyService';

const COMPANY_CACHE_KEY = '@regkasse/pos_company_info_v1';

function asTrimmedString(value: unknown): string {
  return typeof value === 'string' ? value.trim() : '';
}

/** Persist the last successful GET /api/pos/company payload for offline receipts. */
export async function persistCompanySettingsCache(info: PosCompanyInfo): Promise<void> {
  await storage.setItem(COMPANY_CACHE_KEY, JSON.stringify(info));
}

/** Last cached company header, or null when the POS has never loaded it. */
export async function loadCachedCompanySettings(): Promise<PosCompanyInfo | null> {
  const raw = await storage.getItem(COMPANY_CACHE_KEY);
  if (!raw) return null;
  try {
    const parsed = JSON.parse(raw) as Record<string, unknown>;
    const companyName = asTrimmedString(parsed.companyName);
    if (!companyName) return null;
    return {
      companyName,
      companyAddress: asTrimmedString(parsed.companyAddress),
      taxNumber: asTrimmedString(parsed.taxNumber),
      receiptFooter:
        typeof parsed.receiptFooter === 'string' ? parsed.receiptFooter : null,
      thankYouMessage:
        typeof parsed.thankYouMessage === 'string' ? parsed.thankYouMessage : null,
      companyDescription:
        typeof parsed.companyDescription === 'string' ? parsed.companyDescription : null,
    };
  } catch {
    return null;
  }
}
