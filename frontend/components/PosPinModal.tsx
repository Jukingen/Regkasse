import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  ActivityIndicator,
  KeyboardAvoidingView,
  Modal,
  Platform,
  Pressable,
  StyleSheet,
  Text,
  TextInput,
  View,
} from 'react-native';

import { SoftRadius, SoftSpacing, type SoftPalette } from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { fetchPosPinStatus, type PosPinAttemptStatus } from '../services/api/posPinService';
import { paymentKeyboardAvoidingBehavior } from '../utils/paymentKeyboard';

const DEFAULT_REMAINING_ATTEMPTS = 5;

type PosPinModalProps = {
  visible: boolean;
  description: string;
  onCancel: () => void;
  onSubmit: (pin: string) => Promise<void>;
};

function formatLockout(totalSeconds: number): string {
  const safe = Math.max(0, Math.floor(totalSeconds));
  const minutes = Math.floor(safe / 60);
  const seconds = safe % 60;
  return `${String(minutes).padStart(2, '0')}:${String(seconds).padStart(2, '0')}`;
}

function readFailureStatus(err: unknown): Partial<PosPinAttemptStatus> & { status?: number } {
  if (!err || typeof err !== 'object') return {};
  const candidate = err as {
    status?: number;
    data?: Record<string, unknown>;
    response?: { status?: number; data?: Record<string, unknown> };
  };
  const data = candidate.data ?? candidate.response?.data ?? {};
  const remaining =
    typeof data.remainingAttempts === 'number' ? data.remainingAttempts : undefined;
  const lockout =
    typeof data.lockoutRemainingSeconds === 'number' ? data.lockoutRemainingSeconds : undefined;
  return {
    status: candidate.status ?? candidate.response?.status,
    isLocked: typeof data.isLocked === 'boolean' ? data.isLocked : undefined,
    remainingAttempts: remaining,
    lockoutRemainingSeconds: lockout,
  };
}

export function PosPinModal({ visible, description, onCancel, onSubmit }: PosPinModalProps) {
  const { t } = useTranslation(['common']);
  const theme = useSoftTheme();
  const styles = useMemo(() => createStyles(theme), [theme]);
  const [pin, setPin] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [statusLoading, setStatusLoading] = useState(false);
  const [remainingAttempts, setRemainingAttempts] = useState(DEFAULT_REMAINING_ATTEMPTS);
  const [lockoutRemainingSeconds, setLockoutRemainingSeconds] = useState(0);
  const [isLocked, setIsLocked] = useState(false);

  const applyStatus = useCallback((status: PosPinAttemptStatus) => {
    setIsLocked(status.isLocked);
    setRemainingAttempts(status.isLocked ? 0 : status.remainingAttempts);
    setLockoutRemainingSeconds(status.isLocked ? status.lockoutRemainingSeconds : 0);
  }, []);

  const loadStatus = useCallback(async () => {
    setStatusLoading(true);
    try {
      const status = await fetchPosPinStatus();
      applyStatus(status);
      if (!status.isLocked) {
        setError(null);
      }
    } catch {
      setIsLocked(false);
      setRemainingAttempts(DEFAULT_REMAINING_ATTEMPTS);
      setLockoutRemainingSeconds(0);
    } finally {
      setStatusLoading(false);
    }
  }, [applyStatus]);

  useEffect(() => {
    if (!visible) {
      setPin('');
      setError(null);
      setBusy(false);
      setIsLocked(false);
      setLockoutRemainingSeconds(0);
      setRemainingAttempts(DEFAULT_REMAINING_ATTEMPTS);
      return;
    }
    loadStatus().catch(() => undefined);
  }, [visible, loadStatus]);

  useEffect(() => {
    if (!visible || !isLocked) return undefined;
    const id = setInterval(() => {
      setLockoutRemainingSeconds((current) => {
        if (current <= 1) {
          return 0;
        }
        return current - 1;
      });
    }, 1000);
    return () => {
      clearInterval(id);
    };
  }, [visible, isLocked]);

  useEffect(() => {
    if (!visible || !isLocked || lockoutRemainingSeconds > 0) return;
    loadStatus().catch(() => undefined);
  }, [visible, isLocked, lockoutRemainingSeconds, loadStatus]);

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
    if (isLocked) {
      setError(t('common:pinLocked'));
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
      resetLocal();
    } catch (err: unknown) {
      const failure = readFailureStatus(err);
      if (typeof failure.remainingAttempts === 'number') {
        setRemainingAttempts(failure.remainingAttempts);
      } else {
        setRemainingAttempts((current) => Math.max(0, current - 1));
      }
      const lockedNow =
        failure.isLocked === true ||
        failure.status === 429 ||
        (typeof failure.remainingAttempts === 'number' && failure.remainingAttempts <= 0);
      if (lockedNow) {
        setIsLocked(true);
        setRemainingAttempts(0);
        setLockoutRemainingSeconds(
          typeof failure.lockoutRemainingSeconds === 'number' && failure.lockoutRemainingSeconds > 0
            ? failure.lockoutRemainingSeconds
            : 300
        );
        setError(t('common:pinLocked'));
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
      <KeyboardAvoidingView
        style={styles.backdrop}
        behavior={paymentKeyboardAvoidingBehavior()}
        keyboardVerticalOffset={Platform.OS === 'ios' ? 24 : 0}
        testID="pos-pin-keyboard">
        <View style={styles.card} accessibilityViewIsModal>
          <Text style={styles.title}>{t('common:pinEnter')}</Text>
          <Text style={styles.description}>{description}</Text>
          {isLocked ? (
            <Text style={styles.lockout} testID="pos-pin-lockout">
              {t('common:pinLockedFor', { time: formatLockout(lockoutRemainingSeconds) })}
            </Text>
          ) : (
            <Text style={styles.attempts} testID="pos-pin-attempts">
              {t('common:pinRemainingAttempts', { count: remainingAttempts })}
            </Text>
          )}
          <TextInput
            value={pin}
            onChangeText={(value) => {
              setPin(value.replace(/[^0-9]/g, '').slice(0, 4));
            }}
            keyboardType="number-pad"
            secureTextEntry
            maxLength={4}
            editable={!busy && !isLocked && !statusLoading}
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
              disabled={busy || isLocked || statusLoading}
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
      </KeyboardAvoidingView>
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
    attempts: {
      fontSize: 14,
      color: theme.textMuted,
    },
    lockout: {
      fontSize: 15,
      fontWeight: '600',
      color: theme.errorText,
    },
    input: {
      minHeight: 44,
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
