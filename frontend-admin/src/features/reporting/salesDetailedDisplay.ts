import dayjs, { type Dayjs } from 'dayjs';

/** Inclusive window ending today: today and the 29 days before it. */
export function defaultSalesRange(now: Dayjs = dayjs()): [Dayjs, Dayjs] {
  const end = now.startOf('day');
  return [end.subtract(29, 'day'), end];
}

const KNOWN_PERCENT_RATES = [0, 10, 13, 20];

/**
 * Display rate implied by a group's net and VAT. Exact Austrian rates stay whole
 * numbers. A mixed group falls back to one decimal so it is not labeled as a statutory rate.
 */
export function formatVatRate(net: number, vat: number): string {
  if (!Number.isFinite(net) || !Number.isFinite(vat)) return '—';
  if (Math.abs(net) < 0.005) return Math.abs(vat) < 0.005 ? '0%' : '—';

  const percent = (vat / net) * 100;
  const known = KNOWN_PERCENT_RATES.find((rate) => Math.abs(percent - rate) < 0.2);
  if (known !== undefined) return `${known}%`;
  if (Math.abs(percent - 4.9) < 0.2) return '4,9%';

  return `${percent.toLocaleString('de-AT', { minimumFractionDigits: 1, maximumFractionDigits: 1 })}%`;
}

/** Keep the object URL alive until the browser has started the download. */
export function triggerBlobDownload(blob: Blob, fileName: string): void {
  const url = URL.createObjectURL(blob);
  const anchor = document.createElement('a');
  anchor.href = url;
  anchor.download = fileName;
  anchor.rel = 'noopener';
  anchor.style.display = 'none';
  document.body.appendChild(anchor);
  anchor.click();
  anchor.remove();
  window.setTimeout(() => URL.revokeObjectURL(url), 1500);
}
