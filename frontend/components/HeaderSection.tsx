import { Ionicons } from '@expo/vector-icons';
import React, { useMemo } from 'react';
import {
  SoftPosUi,
  SoftRadius,
  SoftShadows,
  SoftSpacing,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { useTranslation } from 'react-i18next';
import { View, Text, StyleSheet, TouchableOpacity } from 'react-native';


interface HeaderSectionProps {
  user: any;
  selectedTable: string;
  pendingOrdersCount: number;
  onShowOrderManager: () => void;
  onShowFavoritesManager: () => void;
  onShowTableManager: () => void;
  onQuickAction: (action: string) => void;
}

const HeaderSection: React.FC<HeaderSectionProps> = ({
  user,
  selectedTable,
  pendingOrdersCount,
  onShowOrderManager,
  onShowFavoritesManager,
  onShowTableManager,
  onQuickAction,
}) => {
  const { t } = useTranslation(['checkout', 'common']);
  const theme = useSoftTheme();
  const styles = useMemo(() => createMigratedStyles(theme), [theme]);


  return (
    <View style={styles.header}>
      <View style={styles.headerInfo}>
        <Text style={styles.headerTitle}>{t('checkout:title')}</Text>
        <Text style={styles.headerSubtitle}>
          {user?.firstName} {user?.lastName}
          {selectedTable && ` • Tisch ${selectedTable}`}
        </Text>
      </View>
      <View style={styles.headerActions}>
        {/* Bekleyen Siparişler Butonu */}
        <TouchableOpacity style={styles.headerActionButton} onPress={onShowOrderManager}>
          <Ionicons name="time-outline" size={18} color={theme.textInverse} />
          <Text style={styles.headerActionText}>{t('checkout:header.orders', 'Bestellungen')}</Text>
          {pendingOrdersCount > 0 && (
            <View style={styles.headerBadge}>
              <Text style={styles.headerBadgeText}>{pendingOrdersCount}</Text>
            </View>
          )}
        </TouchableOpacity>

        {/* Favori Ürünler Butonu */}
        <TouchableOpacity style={styles.headerActionButton} onPress={onShowFavoritesManager}>
          <Ionicons name="heart-outline" size={18} color={theme.textInverse} />
          <Text style={styles.headerActionText}>{t('checkout:header.favorites', 'Favoriten')}</Text>
        </TouchableOpacity>

        {/* Ausstehende Bestellungen Butonu */}
        <TouchableOpacity
          style={styles.headerActionButton}
          onPress={() => {
            onQuickAction('orders');
          }}>
          <Ionicons name="list-outline" size={18} color={theme.textInverse} />
          <Text style={styles.headerActionText}>{t('checkout:header.pending', 'Ausstehende')}</Text>
          {pendingOrdersCount > 0 && (
            <View style={styles.headerBadge}>
              <Text style={styles.headerBadgeText}>{pendingOrdersCount}</Text>
            </View>
          )}
        </TouchableOpacity>

        {/* Masa Yönetimi Butonu */}
        <TouchableOpacity style={styles.headerActionButton} onPress={onShowTableManager}>
          <Ionicons name="grid-outline" size={18} color={theme.textInverse} />
          <Text style={styles.headerActionText}>{t('checkout:header.tables', 'Tische')}</Text>
        </TouchableOpacity>
      </View>
    </View>
  );
};

function createMigratedStyles(theme: SoftPalette) {
  return StyleSheet.create({
  header: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    padding: SoftSpacing.md,
    backgroundColor: theme.accentDark,
  },
  headerInfo: {
    flex: 1,
  },
  headerTitle: {
    ...SoftTypography.h2,
    color: theme.textInverse,
    fontWeight: 'bold',
  },
  headerSubtitle: {
    ...SoftTypography.body,
    color: theme.textInverse,
    opacity: 0.9,
    marginTop: SoftSpacing.xs,
  },
  headerActions: {
    flexDirection: 'row',
    gap: SoftSpacing.sm,
  },
  headerActionButton: {

    minHeight: SoftPosUi.touchTargetMin,
    flexDirection: 'row',
    alignItems: 'center',
    backgroundColor: theme.accentLight,
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
    marginRight: SoftSpacing.sm,
    position: 'relative',
  },
  headerActionText: {
    ...SoftTypography.caption,
    color: theme.textInverse,
    fontWeight: '600',
    marginLeft: SoftSpacing.xs,
    fontSize: 12,
  },
  headerBadge: {
    position: 'absolute',
    top: -5,
    right: -5,
    backgroundColor: theme.errorText,
    borderRadius: 10,
    minWidth: 18,
    height: 18,
    justifyContent: 'center',
    alignItems: 'center',
  },
  headerBadgeText: {
    color: theme.textInverse,
    fontSize: 10,
    fontWeight: 'bold',
  },
});
}

export default HeaderSection;
