import { Buffer } from 'buffer';

/** Cross-platform Blob → Base64. Avoids FileReader, which is missing on some native runtimes. */
export async function blobToBase64(blob: Blob): Promise<string> {
  const buffer = await blob.arrayBuffer();
  return Buffer.from(buffer).toString('base64');
}
