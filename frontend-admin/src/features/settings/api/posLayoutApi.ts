import { customInstance } from '@/lib/axios';

export type CartPosition = 'left' | 'right';

export type PosUiConfig = {
  storno: boolean;
  voucher: boolean;
  cartPosition: CartPosition;
};

type PosUiConfigDto = {
  storno?: boolean;
  voucher?: boolean;
  cartPosition?: string;
  Storno?: boolean;
  Voucher?: boolean;
  CartPosition?: string;
};

function mapFromApi(dto: PosUiConfigDto): PosUiConfig {
  const cart = dto.cartPosition ?? dto.CartPosition;
  return {
    storno: dto.storno ?? dto.Storno ?? true,
    voucher: dto.voucher ?? dto.Voucher ?? true,
    cartPosition: cart === 'right' ? 'right' : 'left',
  };
}

export async function fetchPosUiConfig(): Promise<PosUiConfig> {
  const res = await customInstance<PosUiConfigDto>({
    url: '/api/admin/pos-ui',
    method: 'GET',
  });
  return mapFromApi(res);
}

export async function updatePosUiConfig(payload: PosUiConfig): Promise<PosUiConfig> {
  const res = await customInstance<PosUiConfigDto>({
    url: '/api/admin/pos-ui',
    method: 'PUT',
    data: payload,
  });
  return mapFromApi(res);
}
