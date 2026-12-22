import { useRouter } from 'expo-router';
import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  ActivityIndicator,
  ScrollView,
  StyleSheet,
  Text,
  TouchableOpacity,
  View,
} from 'react-native';

import { type SoftPalette } from '../../constants/SoftTheme';
import { useSoftTheme } from '../../hooks/useSoftTheme';
import type { CustomerTenantProfile, CustomerTenantMenu } from '../../services/customerApp/publicTenantApi';
import { loadTenantMenu } from '../../services/customerApp/publicTenantApi';

type Props = {
  tenant: CustomerTenantProfile;
  onChangeTenant: () => void;
};

function money(value: number, currency: string): string {
  try {
    return new Intl.NumberFormat('de-AT', { style: 'currency', currency }).format(value);
  } catch {
    return `€ ${value.toFixed(2)}`;
  }
}

/**
 * Shared customer app shell for one selected tenant (menu + portal links).
 * UI: German (de-DE).
 */
export function TenantApp({ tenant, onChangeTenant }: Props) {
  const { t } = useTranslation('orders');
  const router = useRouter();
  const theme = useSoftTheme();
  const styles = useMemo(() => createTenantAppStyles(theme), [theme]);
  const [menu, setMenu] = useState<CustomerTenantMenu | null>(null);
  const [loadingMenu, setLoadingMenu] = useState(true);

  useEffect(() => {
    let cancelled = false;
    setLoadingMenu(true);
    void loadTenantMenu(tenant.slug)
      .then((m) => {
        if (!cancelled) setMenu(m);
      })
      .catch(() => {
        if (!cancelled) setMenu({ slug: tenant.slug, currency: 'EUR', items: [] });
      })
      .finally(() => {
        if (!cancelled) setLoadingMenu(false);
      });
    return () => {
      cancelled = true;
    };
  }, [tenant.slug]);

  const openTracker = useCallback(() => {
    router.push('/order-tracker');
  }, [router]);

  const openDashboard = useCallback(() => {
    router.push('/customer/dashboard');
  }, [router]);

  const heroColor = tenant.primaryColor || theme.accentDark;
  const sectionColor = tenant.accentColor || theme.accentText;

  return (
    <ScrollView contentContainerStyle={styles.container}>
      <View style={[styles.hero, { backgroundColor: heroColor }]}>
        <Text style={styles.heroTitle}>{tenant.displayName}</Text>
        {tenant.description ? <Text style={styles.heroDesc}>{tenant.description}</Text> : null}
      </View>

      <View style={styles.actions}>
        <TouchableOpacity style={styles.actionBtn} onPress={openTracker}>
          <Text style={styles.actionText}>{t('customerApp.orderStatus')}</Text>
        </TouchableOpacity>
        <TouchableOpacity style={styles.actionBtnSecondary} onPress={openDashboard}>
          <Text style={styles.actionTextSecondary}>{t('customerApp.myPortal')}</Text>
        </TouchableOpacity>
        <TouchableOpacity onPress={onChangeTenant}>
          <Text style={styles.changeLink}>{t('customerApp.changeRestaurant')}</Text>
        </TouchableOpacity>
      </View>

      <Text style={[styles.sectionTitle, { color: sectionColor }]}>
        {t('customerApp.menu')}
      </Text>

      {loadingMenu ? (
        <ActivityIndicator color={heroColor} style={{ marginTop: 16 }} />
      ) : menu && menu.items.length > 0 ? (
        menu.items.map((item) => (
          <View key={item.id || item.name} style={styles.menuRow}>
            <View style={styles.menuMain}>
              <Text style={styles.menuName}>{item.name}</Text>
              {item.categoryName ? <Text style={styles.menuCat}>{item.categoryName}</Text> : null}
            </View>
            <Text style={styles.menuPrice}>{money(item.price, menu.currency)}</Text>
          </View>
        ))
      ) : (
        <Text style={styles.empty}>{t('customerApp.menuEmpty')}</Text>
      )}

      {(tenant.address || tenant.phone) && (
        <View style={styles.contact}>
          {tenant.address ? <Text style={styles.contactLine}>{tenant.address}</Text> : null}
          {tenant.phone ? <Text style={styles.contactLine}>{tenant.phone}</Text> : null}
        </View>
      )}
    </ScrollView>
  );
}

function createTenantAppStyles(theme: SoftPalette) {
  return StyleSheet.create({
    container: {
      paddingBottom: 40,
      backgroundColor: theme.bgPrimary,
      flexGrow: 1,
    },
    hero: {
      paddingHorizontal: 20,
      paddingVertical: 28,
    },
    heroTitle: {
      fontSize: 26,
      fontWeight: '700',
      color: theme.textInverse,
    },
    heroDesc: {
      marginTop: 8,
      fontSize: 14,
      color: theme.textInverseMuted,
      lineHeight: 20,
    },
    actions: {
      padding: 16,
      gap: 10,
    },
    actionBtn: {
      backgroundColor: theme.accentDark,
      borderRadius: 10,
      paddingVertical: 14,
      alignItems: 'center',
    },
    actionBtnSecondary: {
      backgroundColor: theme.bgCard,
      borderRadius: 10,
      paddingVertical: 14,
      alignItems: 'center',
      borderWidth: 1,
      borderColor: theme.border,
    },
    actionText: {
      color: theme.textInverse,
      fontWeight: '600',
      fontSize: 15,
    },
    actionTextSecondary: {
      color: theme.textPrimary,
      fontWeight: '600',
      fontSize: 15,
    },
    changeLink: {
      textAlign: 'center',
      color: theme.accentText,
      marginTop: 4,
      fontSize: 14,
    },
    sectionTitle: {
      paddingHorizontal: 16,
      fontSize: 16,
      fontWeight: '700',
      marginBottom: 8,
    },
    menuRow: {
      flexDirection: 'row',
      justifyContent: 'space-between',
      paddingHorizontal: 16,
      paddingVertical: 12,
      borderBottomWidth: StyleSheet.hairlineWidth,
      borderBottomColor: theme.border,
      backgroundColor: theme.bgCard,
    },
    menuMain: {
      flex: 1,
      paddingRight: 12,
    },
    menuName: {
      fontSize: 15,
      fontWeight: '600',
      color: theme.textPrimary,
    },
    menuCat: {
      fontSize: 12,
      color: theme.textSecondary,
      marginTop: 2,
    },
    menuPrice: {
      fontSize: 15,
      fontWeight: '700',
      color: theme.textPrimary,
    },
    empty: {
      padding: 16,
      color: theme.textSecondary,
    },
    contact: {
      marginTop: 24,
      paddingHorizontal: 16,
    },
    contactLine: {
      fontSize: 13,
      color: theme.textSecondary,
      marginBottom: 4,
    },
  });
}
