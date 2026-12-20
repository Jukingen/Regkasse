import { Platform } from 'react-native';

import { blobToBase64 } from './blobToBase64';
import {
  formatDailyClosingReportHtml,
  type DailyClosingReportLabels,
} from './dailyClosingReportFormat';
import { writeBase64ToDocumentFile } from './documentFile';
import { printHtmlAsync, printPdfUriAsync } from './expoPrintShare';
import type { PosDailyClosingReportDto } from '../services/api/shiftService';

export type { DailyClosingReportLabels } from './dailyClosingReportFormat';

async function printWeb(html: string): Promise<void> {
  await new Promise<void>((resolve, reject) => {
    try {
      const iframe = document.createElement('iframe');
      iframe.style.display = 'none';
      document.body.appendChild(iframe);

      const iframeDoc = iframe.contentDocument || iframe.contentWindow?.document;
      if (!iframeDoc) {
        throw new Error('Failed to access iframe document');
      }

      iframeDoc.open();
      iframeDoc.write(html);
      iframeDoc.close();

      iframe.onload = () => {
        setTimeout(() => {
          try {
            iframe.contentWindow?.focus();
            iframe.contentWindow?.print();
            setTimeout(() => {
              if (document.body.contains(iframe)) {
                document.body.removeChild(iframe);
              }
              resolve();
            }, 1000);
          } catch (err) {
            if (document.body.contains(iframe)) {
              document.body.removeChild(iframe);
            }
            reject(err);
          }
        }, 300);
      };
    } catch (error) {
      reject(error);
    }
  });
}

export async function printDailyClosingReport(
  report: PosDailyClosingReportDto,
  labels: DailyClosingReportLabels,
  formatLocale: string
): Promise<void> {
  const html = formatDailyClosingReportHtml(report, labels, formatLocale);
  if (Platform.OS === 'web') {
    await printWeb(html);
    return;
  }
  await printHtmlAsync(html);
}

async function printWebPdf(blob: Blob): Promise<void> {
  await new Promise<void>((resolve, reject) => {
    try {
      const url = URL.createObjectURL(blob);
      const iframe = document.createElement('iframe');
      iframe.style.display = 'none';
      iframe.src = url;
      document.body.appendChild(iframe);
      iframe.onload = () => {
        setTimeout(() => {
          try {
            iframe.contentWindow?.focus();
            iframe.contentWindow?.print();
            setTimeout(() => {
              if (document.body.contains(iframe)) {
                document.body.removeChild(iframe);
              }
              URL.revokeObjectURL(url);
              resolve();
            }, 1000);
          } catch (err) {
            if (document.body.contains(iframe)) {
              document.body.removeChild(iframe);
            }
            URL.revokeObjectURL(url);
            reject(err);
          }
        }, 400);
      };
    } catch (error) {
      reject(error);
    }
  });
}

/** Prints a server-generated daily closing PDF (multi-language). */
export async function printDailyClosingReportPdf(
  blob: Blob,
  dailyClosingId: string
): Promise<void> {
  if (Platform.OS === 'web' && typeof document !== 'undefined') {
    await printWebPdf(blob);
    return;
  }

  const base64 = await blobToBase64(blob);
  const fileUri = writeBase64ToDocumentFile(`tagesabschluss_${dailyClosingId}.pdf`, base64);
  await printPdfUriAsync(fileUri);
}
