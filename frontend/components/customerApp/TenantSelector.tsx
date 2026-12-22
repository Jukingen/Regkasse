import React, { useCallback, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  ActivityIndicator,
  StyleSheet,
  Text,
  TextInput,
  TouchableOpacity,
  View,
} from 'react-native';

import { type SoftPalette } from '../../constants/SoftTheme';
import { useSoftTheme } from '../../hooks/useSoftTheme';
import { parseTenantSlugFromPayload } from '../../services/customerApp/customerTenantStorage';

type Props = {
  onSelect: (slug: string) => void;
  isLoading?: boolean;
  errorKey?: string | null;
};

/**
 * Shared customer app: pick restaurant by slug or paste QR / deep link.
 * UI: German (de-DE).
 */
export function TenantSelector({ onSelect, isLoading, errorKey }: Props) {
  const { t } = useTranslation('orders');
  const theme = useSoftTheme();
  const styles = useMemo(() => createTenantSelectorStyles(theme), [theme]);
  const [input, setInput] = useState('');

  const onConfirm = useCallback(() => {
    const slug = parseTenantSlugFromPayload(input) ?? input.trim().toLowerCase();
    if (!slug) return;
    onSelect(slug);
  }, [input, onSelect]);

  return (
    <View style={styles.wrap}>
      <Text style={styles.title}>{t('customerApp.selectTitle')}</Text>
      <Text style={styles.subtitle}>{t('customerApp.selectSubtitle')}</Text>

      <TextInput
        style={styles.input}
        placeholder={t('customerApp.slugPlaceholder')}
        placeholderTextColor={theme.textMuted}
        autoCapitalize="none"
        autoCorrect={false}
        value={input}
        onChangeText={setInput}
        onSubmitEditing={onConfirm}
        returnKeyType="go"
        editable={!isLoading}
      />

      <TouchableOpacity
        style={[styles.button, isLoading && styles.buttonDisabled]}
        onPress={onConfirm}
        disabled={isLoading}>
        {isLoading ? (
          <ActivityIndicator color={theme.textInverse} />
        ) : (
          <Text style={styles.buttonText}>{t('customerApp.continue')}</Text>
        )}
      </TouchableOpacity>

      {errorKey === 'not_found' ? (
        <Text style={styles.error}>{t('customerApp.notFound')}</Text>
      ) : null}
      {errorKey === 'load_failed' ? (
        <Text style={styles.error}>{t('customerApp.loadFailed')}</Text>
      ) : null}
    </View>
  );
}

function createTenantSelectorStyles(theme: SoftPalette) {
  return StyleSheet.create({
    wrap: {
      flex: 1,
      padding: 20,
      justifyContent: 'center',
      backgroundColor: theme.bgPrimary,
    },
    title: {
      fontSize: 24,
      fontWeight: '700',
      color: theme.textPrimary,
      marginBottom: 8,
    },
    subtitle: {
      fontSize: 14,
      color: theme.textSecondary,
      marginBottom: 20,
      lineHeight: 20,
    },
    input: {
      backgroundColor: theme.bgCard,
      borderWidth: 1,
      borderColor: theme.border,
      borderRadius: 10,
      paddingHorizontal: 14,
      paddingVertical: 12,
      fontSize: 16,
      color: theme.textPrimary,
      marginBottom: 12,
    },
    button: {
      backgroundColor: theme.accentDark,
      borderRadius: 10,
      paddingVertical: 14,
      alignItems: 'center',
    },
    buttonDisabled: {
      opacity: 0.7,
    },
    buttonText: {
      color: theme.textInverse,
      fontSize: 16,
      fontWeight: '600',
    },
    error: {
      color: theme.errorText,
      marginTop: 12,
    },
  });
}
