import { useFocusEffect } from 'expo-router';
import React, { useCallback, useState } from 'react';
import { useTranslation } from 'react-i18next';

import { DatePicker } from '../../components/DatePicker';
import { TagesumsatzView } from '../../components/tagesumsatz/TagesumsatzView';
import { useCashRegister } from '../../hooks/useCashRegister';
import { fetchDailySalesSummary } from '../../services/api/dailySalesService';
import type { DailySalesSummary } from '../../services/api/parseDailySalesSummary';

function formatGermanDate(date: Date): string {
  const day = String(date.getDate()).padStart(2, '0');
  const month = String(date.getMonth() + 1).padStart(2, '0');
  return `${day}.${month}.${date.getFullYear()}`;
}

export default function TagesumsatzScreen() {
  const { t } = useTranslation(['reports']);
  const { register } = useCashRegister();
  const [date, setDate] = useState(() => new Date());
  const [summary, setSummary] = useState<DailySalesSummary | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const next = await fetchDailySalesSummary(date, register?.id);
      setSummary(next);
    } catch {
      setError(t('reports:tagesumsatz.loadFailed'));
    } finally {
      setLoading(false);
    }
  }, [date, register?.id, t]);

  useFocusEffect(
    useCallback(() => {
      load().catch(() => undefined);
    }, [load])
  );

  return (
    <TagesumsatzView
      dateLabel={formatGermanDate(date)}
      summary={summary}
      loading={loading}
      error={error}
      onRefresh={() => {
        load().catch(() => undefined);
      }}
      dateControl={
        <DatePicker
          value={date}
          onChange={(next) => {
            if (next) setDate(next);
          }}
          label={t('reports:tagesumsatz.date')}
        />
      }
    />
  );
}
