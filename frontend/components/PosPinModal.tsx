import React, { useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  Modal,
  View,
  Text,
  TextInput,
  Pressable,
  StyleSheet,
  ActivityIndicator,
} from 'react-native';

import { SoftRadius, SoftSpacing, type SoftPalette } from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';

const MAX_ATTEMPTS = 5;
const LOCK_MS = 5 * 60 * 1000;

type PosPinModalProps = {
  visible: boolean;
  description: string;
  onCancel: () => void;
  onSubmit: (pin: string) => Promise<void>;
};

export function PosPinModal({ visible, description, onCancel, onSubmit }: PosPinModalProps) {
  const { t } = useTranslation(['common']);
  const theme = useSoftTheme();
  const styles = useMemo(() => createStyles(theme), [theme]);
  const [pin, setPin] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [attempts, setAttempts] = useState(0);
  const [lockedUntil, setLockedUntil] = useState<number | null>(null);
  const [nowMs, setNowMs] = useState(() => Date.now());

  useEffect(() => {
    if (lockedUntil == null) return undefined;
    const id = setInterval(() => {
      setNowMs(Date.now());
    }, 1000);
    return () => {
      clearInterval(id);
    };
  }, [lockedUntil]);

  const locked = lockedUntil != null && nowMs < lockedUntil;

  const resetLocal = () => {
    setPin('');
    setError(null);
    setBusy(false);
  };

  const handleCancel = () => {
    resetLocal();
    onCancel();
  };

  const handleConfirm = async () => {
    if (locked) {
      setError(t('common:pinTooManyAttempts'));
      return;
    }
    if (!/^[0-9]{4}$/.test(pin)) {
      setError(t('common:pinWrong'));
      return;
    }
    setBusy(true);
    setError(null);
    try {
      await onSubmit(pin);
      setAttempts(0);
      setLockedUntil(null);
      resetLocal();
    } catch (err: unknown) {
      const status =
        typeof err === 'object' && err !== null && 'response' in err
          ? (err as { response?: { status?: number } }).response?.status
          : undefined;
      const nextAttempts = attempts + 1;
      setAttempts(nextAttempts);
      if (status === 429 || nextAttempts >= MAX_ATTEMPTS) {
        setLockedUntil(Date.now() + LOCK_MS);
        setError(t('common:pinTooManyAttempts'));
      } else {
        setError(t('common:pinWrong'));
      }
      setPin('');
    } finally {
      setBusy(false);
    }
  };

  return (
    <Modal visible={visible} transparent animationType="fade" onRequestClose={handleCancel}>
      <View style={styles.backdrop}>
        <View style={styles.card} accessibilityViewIsModal>
          <Text style={styles.title}>{t('common:pinEnter')}</Text>
          <Text style={styles.description}>{description}</Text>
          <TextInput
            value={pin}
            onChangeText={(value) => {
              setPin(value.replace(/[^0-9]/g, '').slice(0, 4));
            }}
            keyboardType="number-pad"
            secureTextEntry
            maxLength={4}
            editable={!busy && !locked}
            style={styles.input}
            accessibilityLabel={t('common:pinEnter')}
            testID="pos-pin-input"
          />
          {error ? (
            <Text style={styles.error} testID="pos-pin-error">
              {error}
            </Text>
          ) : null}
          <View style={styles.actions}>
            <Pressable
              onPress={handleCancel}
              style={[styles.button, styles.buttonSecondary]}
              accessibilityRole="button"
              testID="pos-pin-cancel">
              <Text style={styles.buttonSecondaryText}>{t('common:cancel')}</Text>
            </Pressable>
            <Pressable
              onPress={() => {
                handleConfirm().catch(() => {
                  setError(t('common:pinWrong'));
                });
              }}
              disabled={busy || locked}
              style={[styles.button, styles.buttonPrimary]}
              accessibilityRole="button"
              testID="pos-pin-confirm">
              {busy ? (
                <ActivityIndicator color="#fff" />
              ) : (
                <Text style={styles.buttonPrimaryText}>{t('common:confirm')}</Text>
              )}
            </Pressable>
          </View>
        </View>
      </View>
    </Modal>
  );
}

function createStyles(theme: SoftPalette) {
  return StyleSheet.create({
    backdrop: {
      flex: 1,
      backgroundColor: 'rgba(0,0,0,0.45)',
      alignItems: 'center',
      justifyContent: 'center',
      padding: SoftSpacing.lg,
    },
    card: {
      width: '100%',
      maxWidth: 360,
      backgroundColor: theme.bgCard,
      borderRadius: SoftRadius.lg,
      padding: SoftSpacing.lg,
      gap: SoftSpacing.sm,
    },
    title: {
      fontSize: 20,
      fontWeight: '700',
      color: theme.textPrimary,
    },
    description: {
      fontSize: 15,
      color: theme.textMuted,
    },
    input: {
      borderWidth: 1,
      borderColor: theme.border,
      borderRadius: SoftRadius.md,
      paddingHorizontal: SoftSpacing.md,
      paddingVertical: SoftSpacing.sm,
      fontSize: 24,
      letterSpacing: 8,
      textAlign: 'center',
      color: theme.textPrimary,
    },
    error: {
      color: theme.errorText,
      fontSize: 14,
    },
    actions: {
      flexDirection: 'row',
      justifyContent: 'flex-end',
      gap: SoftSpacing.sm,
      marginTop: SoftSpacing.sm,
    },
    button: {
      minHeight: 44,
      minWidth: 110,
      borderRadius: SoftRadius.md,
      alignItems: 'center',
      justifyContent: 'center',
      paddingHorizontal: SoftSpacing.md,
    },
    buttonSecondary: {
      backgroundColor: theme.bgCard,
      borderWidth: 1,
      borderColor: theme.border,
    },
    buttonSecondaryText: {
      color: theme.textPrimary,
      fontWeight: '600',
    },
    buttonPrimary: {
      backgroundColor: theme.accent,
    },
    buttonPrimaryText: {
      color: '#fff',
      fontWeight: '700',
    },
  });
}
