'use client';

import { keepPreviousData, useQuery } from '@tanstack/react-query';

import { customInstance } from '@/lib/axios';

export type ElmahErrorRow = {
  errorId: string;
  application: string;
  host: string;
  type: string;
  source: string;
  message: string;
  user?: string | null;
  statusCode: number;
  timeUtc: string;
  allXml?: string | null;
};

export type ElmahErrorListQuery = {
  page: number;
  pageSize: number;
  search?: string;
  statusCode?: number;
};

type ElmahErrorListResponse = {
  items?: ElmahErrorRow[] | null;
  totalCount?: number;
};

export type ElmahErrorListResult = {
  items: ElmahErrorRow[];
  totalCount: number;
};

async function fetchElmahErrors(query: ElmahErrorListQuery): Promise<ElmahErrorListResult> {
  const data = await customInstance<ElmahErrorListResponse>({
    url: '/api/admin/errors',
    method: 'GET',
    params: {
      page: query.page,
      pageSize: query.pageSize,
      ...(query.search ? { search: query.search } : {}),
      ...(query.statusCode != null ? { statusCode: query.statusCode } : {}),
    },
  });
  return {
    items: data.items ?? [],
    totalCount: data.totalCount ?? 0,
  };
}

export function useElmahErrors(query: ElmahErrorListQuery) {
  return useQuery({
    queryKey: ['elmah-errors', query],
    queryFn: () => fetchElmahErrors(query),
    placeholderData: keepPreviousData,
  });
}
