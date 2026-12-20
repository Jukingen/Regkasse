import { describe, expect, it } from '@jest/globals';

import { blobToBase64 } from '../utils/blobToBase64';

describe('blobToBase64', () => {
  it('encodes blob bytes without FileReader', async () => {
    const blob = new Blob(['POS'], { type: 'text/plain' });
    await expect(blobToBase64(blob)).resolves.toBe(Buffer.from('POS').toString('base64'));
  });
});
