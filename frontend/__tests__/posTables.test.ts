import { beforeEach, describe, expect, it, jest } from '@jest/globals';

import { apiClient } from '../services/api/config';
import { getEffectiveTables, resetUserLayout, saveUserLayout, toUserLayoutSaveItems } from '../services/api/posTables';
import type { EffectiveTableDto } from '../services/api/posTables';

jest.mock('../services/api/config', () => ({
  apiClient: {
    get: jest.fn(),
    put: jest.fn(),
    delete: jest.fn(),
  },
}));

const get = apiClient.get as unknown as jest.MockedFunction<(url: string) => Promise<unknown>>;
const put = apiClient.put as unknown as jest.MockedFunction<
  (url: string, body?: unknown) => Promise<unknown>
>;
const del = apiClient.delete as unknown as jest.MockedFunction<(url: string) => Promise<unknown>>;

const row: EffectiveTableDto = {
  id: 'table-1',
  number: 1,
  name: 'Terrasse',
  x: 0,
  y: 0,
  width: 120,
  height: 80,
  nameFrom: 'tenant',
  geometryFrom: 'tenant',
};

describe('posTables client', () => {
  beforeEach(() => {
    get.mockReset();
    put.mockReset();
    del.mockReset();
  });

  it.each([401, 403, 404])('returns an empty list on HTTP %s so the POS can use posChrome', async (status) => {
    get.mockRejectedValue({ response: { status } });
    await expect(getEffectiveTables()).resolves.toEqual([]);
  });

  it('returns an empty list when the request never reaches the API', async () => {
    get.mockRejectedValue(new Error('network'));
    await expect(getEffectiveTables()).resolves.toEqual([]);
  });

  it('reads the effective items array', async () => {
    get.mockResolvedValue({ items: [row] });
    await expect(getEffectiveTables()).resolves.toEqual([row]);
    expect(get).toHaveBeenCalledWith('/pos/tables');
  });

  it('saves geometry and clears the personal layout', async () => {
    put.mockResolvedValue({ items: [{ ...row, x: 40, geometryFrom: 'user' }] });
    del.mockResolvedValue(undefined);
    const saved = await saveUserLayout([
      { posTableId: 'table-1', name: null, x: 40, y: 0, width: 120, height: 80 },
    ]);
    expect(put).toHaveBeenCalledWith('/pos/tables/layout', {
      items: [{ posTableId: 'table-1', name: null, x: 40, y: 0, width: 120, height: 80 }],
    });
    expect(saved[0]?.x).toBe(40);
    await resetUserLayout();
    expect(del).toHaveBeenCalledWith('/pos/tables/layout');
  });

  it('sends a personal name only when the cashier already owns it', () => {
    expect(toUserLayoutSaveItems([row])[0]?.name).toBeNull();
    expect(toUserLayoutSaveItems([{ ...row, nameFrom: 'user', name: 'Fenster' }])[0]?.name).toBe('Fenster');
  });
});
