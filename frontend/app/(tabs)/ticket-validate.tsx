import { Ionicons } from '@expo/vector-icons';
import { useRouter } from 'expo-router';
import React, { useCallback, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  KeyboardAvoidingView,
  Platform,
  Pressable,
  StyleSheet,
  Text,
  TextInput,
  View,
} from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { BarcodeScannerModal } from '../../components/BarcodeScannerModal';
import { SoftRadius, SoftSpacing, SoftTypography, type SoftPalette } from '../../constants/SoftTheme';
import { useVerticalFeatures } from '../../contexts/VerticalProfileContext';
import { useSoftTheme } from '../../hooks/useSoftTheme';
import {
  redeemPosTicket,
  validatePosTicket,
  type TicketValidation,
} from '../../services/api/ticketService';

export default function TicketValidateScreen() {
  const { t } = useTranslation(['verticalProfiles', 'common']);
  const router = useRouter();
  const { posFeatures } = useVerticalFeatures();
  const theme = useSoftTheme();
  const styles = useMemo(() => createTicketValidateStyles(theme), [theme]);
  const [code, setCode] = useState('');
  const [scannerOpen, setScannerOpen] = useState(false);
  const [ticket, setTicket] = useState<TicketValidation | null>(null);
  const [invalid, setInvalid] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const runValidate = useCallback(async (raw: string) => {
    const trimmed = raw.trim();
    setCode(trimmed);
    setError(null);
    setInvalid(false);
    setTicket(null);
    if (!trimmed) return;
    setBusy(true);
    try {
      const result = await validatePosTicket(trimmed);
      if (!result) {
        setInvalid(true);
        return;
      }
      setTicket(result);
    } catch {
      setInvalid(true);
    } finally {
      setBusy(false);
    }
  }, []);

  const runRedeem = useCallback(async () => {
    const trimmed = code.trim();
    if (!trimmed) return;
    setBusy(true);
    setError(null);
    try {
      const result = await redeemPosTicket(trimmed);
      setTicket(result);
      setInvalid(false);
    } catch (err) {
      const codeValue =
        err && typeof err === 'object' && 'code' in err ? String((err as { code?: string }).code) : '';
      if (codeValue === 'TICKET_ALREADY_REDEEMED') {
        setError(t('verticalProfiles:screens.tickets.alreadyRedeemed'));
      } else if (codeValue === 'TICKET_EXPIRED') {
        setError(t('verticalProfiles:screens.tickets.expired'));
      } else {
        setInvalid(true);
        setTicket(null);
      }
    } finally {
      setBusy(false);
    }
  }, [code, t]);

  if (!posFeatures.ticketScan) {
    return (
      <SafeAreaView style={styles.screen}>
        <Text style={styles.title}>{t('verticalProfiles:screens.unavailable')}</Text>
        <Pressable onPress={() => router.back()} accessibilityRole="button">
          <Text style={styles.link}>{t('common:back', { defaultValue: 'Zurück' })}</Text>
        </Pressable>
      </SafeAreaView>
    );
  }

  return (
    <SafeAreaView style={styles.screen}>
      <KeyboardAvoidingView
        style={styles.keyboard}
        behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
      <Text style={styles.title}>{t('verticalProfiles:screens.tickets.title')}</Text>
      <Text style={styles.subtitle}>{t('verticalProfiles:screens.tickets.subtitle')}</Text>

      <TextInput
        value={code}
        onChangeText={setCode}
        autoCapitalize="characters"
        placeholder={t('verticalProfiles:screens.tickets.codePlaceholder')}
        placeholderTextColor={theme.textMuted}
        style={styles.input}
        accessibilityLabel={t('verticalProfiles:screens.tickets.codePlaceholder')}
      />

      <View style={styles.row}>
        <Pressable
          style={styles.button}
          onPress={() => void runValidate(code)}
          disabled={busy}
          accessibilityRole="button"
          accessibilityLabel={t('verticalProfiles:screens.tickets.validate')}>
          <Text style={styles.buttonText}>{t('verticalProfiles:screens.tickets.validate')}</Text>
        </Pressable>
        <Pressable
          style={styles.buttonSecondary}
          onPress={() => setScannerOpen(true)}
          accessibilityRole="button"
          accessibilityLabel={t('verticalProfiles:screens.tickets.scan')}>
          <Ionicons name="qr-code-outline" size={18} color={theme.textPrimary} />
          <Text style={styles.buttonSecondaryText}>{t('verticalProfiles:screens.tickets.scan')}</Text>
        </Pressable>
      </View>

      {invalid ? (
        <Text style={styles.error}>{t('verticalProfiles:screens.tickets.invalid')}</Text>
      ) : null}
      {error ? <Text style={styles.error}>{error}</Text> : null}

      {ticket ? (
        <View style={styles.card}>
          <Text style={styles.status}>
            {ticket.isValid
              ? t('verticalProfiles:screens.tickets.valid')
              : t('verticalProfiles:screens.tickets.invalid')}
          </Text>
          <Text style={styles.meta}>{ticket.displayCode}</Text>
          <Text style={styles.meta}>{ticket.status}</Text>
          {ticket.canRedeem ? (
            <Pressable
              style={styles.redeem}
              onPress={() => void runRedeem()}
              disabled={busy}
              accessibilityRole="button"
              accessibilityLabel={t('verticalProfiles:screens.tickets.redeem')}>
              <Text style={styles.redeemText}>{t('verticalProfiles:screens.tickets.redeem')}</Text>
            </Pressable>
          ) : null}
        </View>
      ) : null}

      <BarcodeScannerModal
        visible={scannerOpen}
        mode="ticket"
        title={t('verticalProfiles:screens.tickets.scan')}
        hint={t('verticalProfiles:screens.tickets.scanHint')}
        onClose={() => setScannerOpen(false)}
        onScan={(payload) => {
          setScannerOpen(false);
          void runValidate(payload);
        }}
      />
      </KeyboardAvoidingView>
    </SafeAreaView>
  );
}

function createTicketValidateStyles(theme: SoftPalette) {
  return StyleSheet.create({
  screen: {
    flex: 1,
    backgroundColor: theme.bgPrimary,
    padding: SoftSpacing.lg,
  },
  keyboard: {
    flex: 1,
    gap: SoftSpacing.md,
  },
  title: {
    ...SoftTypography.h1,
    color: theme.textPrimary,
  },
  subtitle: {
    ...SoftTypography.body,
    color: theme.textSecondary,
  },
  input: {
    minHeight: 44,
    borderWidth: 1,
    borderColor: theme.border,
    borderRadius: SoftRadius.md,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    color: theme.textPrimary,
    backgroundColor: theme.bgCard,
  },
  row: {
    flexDirection: 'row',
    gap: SoftSpacing.sm,
  },
  button: {
    flex: 1,
    minHeight: 44,
    backgroundColor: theme.accent,
    borderRadius: SoftRadius.md,
    paddingVertical: SoftSpacing.sm,
    alignItems: 'center',
    justifyContent: 'center',
  },
  buttonText: {
    color: theme.textInverse,
    fontWeight: '600',
  },
  buttonSecondary: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    minHeight: 44,
    gap: 6,
    borderWidth: 1,
    borderColor: theme.border,
    borderRadius: SoftRadius.md,
    paddingHorizontal: SoftSpacing.md,
    backgroundColor: theme.bgCard,
  },
  buttonSecondaryText: {
    color: theme.textPrimary,
  },
  error: {
    color: theme.error,
  },
  card: {
    backgroundColor: theme.bgCard,
    borderRadius: SoftRadius.md,
    padding: SoftSpacing.md,
    gap: SoftSpacing.sm,
  },
  status: {
    ...SoftTypography.h3,
    color: theme.textPrimary,
  },
  meta: {
    color: theme.textSecondary,
  },
  redeem: {
    marginTop: SoftSpacing.sm,
    minHeight: 44,
    backgroundColor: theme.accentDark,
    borderRadius: SoftRadius.md,
    paddingVertical: SoftSpacing.sm,
    alignItems: 'center',
    justifyContent: 'center',
  },
  redeemText: {
    color: theme.textInverse,
    fontWeight: '600',
  },
  link: {
    color: theme.accentDark,
  },
  });
}
