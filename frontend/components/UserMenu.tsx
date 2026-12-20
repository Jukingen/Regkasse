import { Ionicons } from '@expo/vector-icons';
import { useRouter } from 'expo-router';
import React, { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Modal, Pressable, StyleSheet, Text, Vibration, View } from 'react-native';

import {
  SoftRadius,
  SoftShadows,
  SoftSpacing,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { useAuth } from '../contexts/AuthContext';
import { useCashRegister } from '../hooks/useCashRegister';
import { usePosPermissions } from '../hooks/usePosPermissions';
import { useVerticalFeatures } from '../contexts/VerticalProfileContext';
import { useAdminPermissions } from '../utils/adminPermissions';
import { hasPermission } from '../utils/posPermissions';

function shortRegisterId(id: string): string {
  const trimmed = id.trim();
  if (trimmed.length <= 8) return trimmed;
  return `${trimmed.slice(0, 8)}…`;
}

/** POS UI role labels (de-DE) — aligned with AGENTS.md / Admin display names. */
const ROLE_LABELS: Record<string, string> = {
  SuperAdmin: 'Super-Administrator',
  Manager: 'Mandanten-Admin',
  Cashier: 'Kassierer',
  Waiter: 'Kellner',
  Kitchen: 'Küche',
  Accountant: 'Buchhaltung',
  ReportViewer: 'Berichte (nur Lesen)',
};

function resolveDisplayName(user: {
  username?: string;
  userName?: string;
  firstName?: string;
  lastName?: string;
  email?: string;
}): string {
  const fullName = [user.firstName?.trim(), user.lastName?.trim()].filter(Boolean).join(' ');
  if (fullName) return fullName;
  const name = user.username?.trim() || user.userName?.trim();
  if (name) return name;
  if (user.email?.trim()) return user.email.trim();
  return 'Benutzer';
}

/** Up to two initials for the avatar (name parts or username/email prefix). */
function resolveAvatarInitials(
  user: {
    username?: string;
    userName?: string;
    firstName?: string;
    lastName?: string;
    email?: string;
  },
  displayName: string
): string {
  const first = user.firstName?.trim()?.charAt(0);
  const last = user.lastName?.trim()?.charAt(0);
  if (first || last) {
    return `${(first || '').toUpperCase()}${(last || '').toUpperCase()}`.slice(0, 2) || '?';
  }

  const parts = displayName
    .trim()
    .split(/[\s._-]+/)
    .filter(Boolean);
  if (parts.length >= 2) {
    return `${parts[0].charAt(0)}${parts[1].charAt(0)}`.toUpperCase();
  }
  if (parts.length === 1 && parts[0].length >= 2) {
    return parts[0].slice(0, 2).toUpperCase();
  }
  if (parts.length === 1) {
    return parts[0].charAt(0).toUpperCase();
  }
  return '?';
}

function resolveRoleLabel(role: string | undefined, roles?: string[]): string {
  const primary = role?.trim() || roles?.find(Boolean)?.trim();
  if (!primary) return 'Benutzer';
  return ROLE_LABELS[primary] || primary;
}

/**
 * POS header user chip: avatar initials + name/role, dropdown with Belegliste/settings/admin + Abmelden.
 */
export function UserMenu() {
  const { user, logout } = useAuth();
  const theme = useSoftTheme();
  const styles = useMemo(() => createUserMenuStyles(theme), [theme]);
  const router = useRouter();
  const { t } = useTranslation(['auth', 'navigation', 'receipts', 'verticalProfiles', 'reports']);
  const adminPermissions = useAdminPermissions();
  const { posFeatures } = useVerticalFeatures();
  const [showMenu, setShowMenu] = useState(false);
  const { register } = useCashRegister({ enabled: showMenu });

  const displayName = useMemo(() => (user ? resolveDisplayName(user) : ''), [user]);
  const initials = useMemo(
    () => (user ? resolveAvatarInitials(user, displayName || '?') : '?'),
    [user, displayName]
  );
  const roleLabel = useMemo(() => (user ? resolveRoleLabel(user.role, user.roles) : ''), [user]);

  const canAccessAdmin =
    adminPermissions.canViewLicense ||
    adminPermissions.canManageCashRegisters ||
    adminPermissions.canManageUsers ||
    adminPermissions.canViewReports ||
    adminPermissions.canManageRksv ||
    adminPermissions.canManageTenants;
  const canOpenReceiptList = hasPermission(user, 'sale.view');
  const canOpenDailySales = hasPermission(user, 'report.view');
  const { canCreateSonderbeleg } = usePosPermissions();

  if (!user) return null;

  const closeMenu = () => {
    setShowMenu(false);
  };

  const handleLogout = () => {
    Vibration.vibrate(10);
    closeMenu();
    void logout();
  };

  const handleOpenReceiptList = () => {
    Vibration.vibrate(10);
    closeMenu();
    router.push('/(tabs)/receipt-list' as const);
  };

  const handleOpenDailySales = () => {
    Vibration.vibrate(10);
    closeMenu();
    router.push('/(tabs)/tagesumsatz' as const);
  };

  const handleOpenTicketValidate = () => {
    Vibration.vibrate(10);
    closeMenu();
    router.push('/(tabs)/ticket-validate' as never);
  };

  const handleOpenKitchen = () => {
    Vibration.vibrate(10);
    closeMenu();
    router.push('/(tabs)/kitchen-display' as never);
  };

  const handleOpenFiskalyOps = () => {
    Vibration.vibrate(10);
    closeMenu();
    router.push('/(tabs)/fiskaly-operations' as const);
  };

  const handleOpenSettings = () => {
    Vibration.vibrate(10);
    closeMenu();
    router.push('/(tabs)/settings' as const);
  };

  const handleOpenAdmin = () => {
    Vibration.vibrate(10);
    closeMenu();
    router.push('/(tabs)/admin-menu' as const);
  };

  return (
    <View style={styles.container}>
      <Pressable
        style={({ pressed }) => [styles.userButton, pressed && styles.userButtonPressed]}
        onPress={() => {
          setShowMenu(true);
        }}
        accessibilityRole="button"
        accessibilityLabel={`${initials}, ${displayName}, ${roleLabel}`}
        accessibilityHint={t('auth:logout')}
        hitSlop={6}>
        <View style={styles.avatar}>
          <Text style={styles.avatarText}>{initials}</Text>
        </View>
        <View style={styles.userInfo}>
          <Text style={styles.userName} numberOfLines={1}>
            {displayName}
          </Text>
          <Text style={styles.userRole} numberOfLines={1}>
            {roleLabel}
          </Text>
        </View>
        <View accessibilityElementsHidden importantForAccessibility="no-hide-descendants">
          <Ionicons name="chevron-down" size={14} color={theme.textSecondary} />
        </View>
      </Pressable>

      <Modal transparent visible={showMenu} animationType="fade" onRequestClose={closeMenu}>
        <View style={styles.overlay}>
          <Pressable
            style={styles.overlayDismiss}
            onPress={closeMenu}
            accessibilityRole="button"
            accessibilityLabel="Menü schließen"
          />
          <View style={styles.dropdown}>
            <View style={styles.dropdownHeader}>
              <View style={styles.dropdownAvatar}>
                <Text style={styles.dropdownAvatarText}>{initials}</Text>
              </View>
              <View style={styles.dropdownInfo}>
                <Text style={styles.dropdownName} numberOfLines={1}>
                  {displayName}
                </Text>
                {user.email ? (
                  <Text style={styles.dropdownEmail} numberOfLines={1}>
                    {user.email}
                  </Text>
                ) : null}
                <View style={styles.roleBadge}>
                  <Text style={styles.roleBadgeText} numberOfLines={1}>
                    {roleLabel}
                  </Text>
                </View>
              </View>
            </View>

            {register ? (
              <View
                style={styles.registerContainer}
                accessibilityLabel={`Kasse ${register.name}, ID ${register.id}`}>
                <View style={styles.registerIcon}>
                  <Ionicons name="storefront-outline" size={18} color={theme.accentDark} />
                </View>
                <View style={styles.registerInfo}>
                  <Text style={styles.registerName} numberOfLines={1}>
                    {register.name}
                  </Text>
                  <Text style={styles.registerId} numberOfLines={1}>
                    ID: {shortRegisterId(register.id)}
                  </Text>
                </View>
              </View>
            ) : null}

            <View style={styles.divider} />

            {canOpenReceiptList ? (
              <Pressable
                style={({ pressed }) => [styles.menuItem, pressed && styles.menuItemPressed]}
                onPress={handleOpenReceiptList}
                accessibilityRole="button"
                accessibilityLabel={t('receipts:title')}>
                <Ionicons name="receipt-outline" size={18} color={theme.textPrimary} />
                <Text style={styles.menuItemText}>{t('receipts:title')}</Text>
              </Pressable>
            ) : null}

            {canOpenDailySales ? (
              <Pressable
                style={({ pressed }) => [styles.menuItem, pressed && styles.menuItemPressed]}
                onPress={handleOpenDailySales}
                accessibilityRole="button"
                accessibilityLabel={t('reports:tagesumsatz.title')}>
                <Ionicons name="bar-chart-outline" size={18} color={theme.textPrimary} />
                <Text style={styles.menuItemText}>{t('reports:tagesumsatz.title')}</Text>
              </Pressable>
            ) : null}

            {posFeatures.kitchenDisplay ? (
              <Pressable
                style={({ pressed }) => [styles.menuItem, pressed && styles.menuItemPressed]}
                onPress={handleOpenKitchen}
                accessibilityRole="button"
                accessibilityLabel={t('verticalProfiles:screens.kitchen.menu')}>
                <Ionicons name="fast-food-outline" size={18} color={theme.textPrimary} />
                <Text style={styles.menuItemText}>{t('verticalProfiles:screens.kitchen.menu')}</Text>
              </Pressable>
            ) : null}

            {posFeatures.ticketScan ? (
              <Pressable
                style={({ pressed }) => [styles.menuItem, pressed && styles.menuItemPressed]}
                onPress={handleOpenTicketValidate}
                accessibilityRole="button"
                accessibilityLabel={t('verticalProfiles:screens.tickets.menu')}>
                <Ionicons name="qr-code-outline" size={18} color={theme.textPrimary} />
                <Text style={styles.menuItemText}>{t('verticalProfiles:screens.tickets.menu')}</Text>
              </Pressable>
            ) : null}

            {canCreateSonderbeleg ? (
              <Pressable
                style={({ pressed }) => [styles.menuItem, pressed && styles.menuItemPressed]}
                onPress={handleOpenFiskalyOps}
                accessibilityRole="button"
                accessibilityLabel={t('receipts:fiskalyOps.title')}>
                <Ionicons name="shield-checkmark-outline" size={18} color={theme.textPrimary} />
                <Text style={styles.menuItemText}>{t('receipts:fiskalyOps.title')}</Text>
              </Pressable>
            ) : null}

            <Pressable
              style={({ pressed }) => [styles.menuItem, pressed && styles.menuItemPressed]}
              onPress={handleOpenSettings}
              accessibilityRole="button"
              accessibilityLabel={t('navigation:settings')}>
              <Ionicons name="settings-outline" size={18} color={theme.textPrimary} />
              <Text style={styles.menuItemText}>{t('navigation:settings')}</Text>
            </Pressable>

            {canAccessAdmin ? (
              <Pressable
                style={({ pressed }) => [styles.menuItem, pressed && styles.menuItemPressed]}
                onPress={handleOpenAdmin}
                accessibilityRole="button"
                accessibilityLabel="Admin">
                <Ionicons
                  name="shield-checkmark-outline"
                  size={18}
                  color={theme.textPrimary}
                />
                <Text style={styles.menuItemText}>Admin</Text>
              </Pressable>
            ) : null}

            <View style={styles.divider} />

            <Pressable
              style={({ pressed }) => [styles.menuItem, pressed && styles.logoutItemPressed]}
              onPress={handleLogout}
              accessibilityRole="button"
              accessibilityLabel={t('auth:logout')}>
              <Ionicons name="log-out-outline" size={18} color={theme.error} />
              <Text style={styles.logoutText}>{t('auth:logout')}</Text>
            </Pressable>
          </View>
        </View>
      </Modal>
    </View>
  );
}

function createUserMenuStyles(theme: SoftPalette) {
  return StyleSheet.create({
  container: {
    position: 'relative',
  },
  userButton: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: SoftSpacing.sm,
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: SoftSpacing.xs,
    borderRadius: SoftRadius.md,
    maxWidth: 200,
  },
  userButtonPressed: {
    opacity: 0.85,
  },
  avatar: {
    width: 36,
    height: 36,
    borderRadius: 18,
    backgroundColor: theme.accentDark,
    justifyContent: 'center',
    alignItems: 'center',
  },
  avatarText: {
    color: theme.textInverse,
    fontSize: 13,
    fontWeight: '700',
  },
  userInfo: {
    flexShrink: 1,
    minWidth: 0,
  },
  userName: {
    ...SoftTypography.label,
    fontSize: 14,
    fontWeight: '600',
    color: theme.textPrimary,
    maxWidth: 120,
  },
  userRole: {
    ...SoftTypography.caption,
    fontSize: 12,
    color: theme.textSecondary,
    maxWidth: 120,
  },
  overlay: {
    flex: 1,
    backgroundColor: theme.overlay,
    justifyContent: 'flex-start',
    alignItems: 'flex-end',
    paddingTop: SoftSpacing.xl + SoftSpacing.lg,
    paddingRight: SoftSpacing.md,
  },
  overlayDismiss: {
    ...StyleSheet.absoluteFill,
  },
  dropdown: {
    backgroundColor: theme.bgCard,
    borderRadius: SoftRadius.lg,
    minWidth: 240,
    maxWidth: 320,
    paddingVertical: SoftSpacing.xs,
    zIndex: 1,
    ...SoftShadows.md,
  },
  dropdownHeader: {
    flexDirection: 'row',
    alignItems: 'center',
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm + 2,
  },
  dropdownAvatar: {
    width: 44,
    height: 44,
    borderRadius: 22,
    backgroundColor: theme.accentDark,
    justifyContent: 'center',
    alignItems: 'center',
    marginRight: SoftSpacing.sm + 2,
  },
  dropdownAvatarText: {
    color: theme.textInverse,
    fontSize: 16,
    fontWeight: '700',
  },
  dropdownInfo: {
    flex: 1,
    minWidth: 0,
  },
  dropdownName: {
    ...SoftTypography.h3,
    fontSize: 16,
    fontWeight: '700',
    color: theme.textPrimary,
  },
  dropdownEmail: {
    ...SoftTypography.caption,
    fontSize: 12,
    color: theme.textSecondary,
    marginTop: 2,
  },
  roleBadge: {
    backgroundColor: theme.bgSecondary,
    borderRadius: SoftRadius.sm,
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: 2,
    marginTop: SoftSpacing.xs,
    alignSelf: 'flex-start',
  },
  roleBadgeText: {
    ...SoftTypography.caption,
    fontSize: 12,
    fontWeight: '600',
    color: theme.textSecondary,
  },
  registerContainer: {
    flexDirection: 'row',
    alignItems: 'center',
    paddingHorizontal: SoftSpacing.sm + 2,
    paddingVertical: SoftSpacing.sm,
    backgroundColor: theme.bgSecondary,
    marginHorizontal: SoftSpacing.sm,
    marginBottom: SoftSpacing.xs,
    borderRadius: SoftRadius.md,
  },
  registerIcon: {
    width: 32,
    height: 32,
    borderRadius: SoftRadius.sm,
    backgroundColor: theme.accentLight,
    justifyContent: 'center',
    alignItems: 'center',
    marginRight: SoftSpacing.sm,
  },
  registerInfo: {
    flex: 1,
    minWidth: 0,
  },
  registerName: {
    ...SoftTypography.label,
    fontSize: 14,
    fontWeight: '600',
    color: theme.textPrimary,
  },
  registerId: {
    ...SoftTypography.caption,
    fontSize: 11,
    color: theme.textMuted,
    marginTop: 1,
  },
  divider: {
    height: StyleSheet.hairlineWidth,
    backgroundColor: theme.border,
    marginHorizontal: SoftSpacing.sm,
  },
  menuItem: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: SoftSpacing.sm,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm + 2,
  },
  menuItemPressed: {
    backgroundColor: theme.bgSecondary,
  },
  menuItemText: {
    ...SoftTypography.label,
    fontSize: 14,
    color: theme.textPrimary,
    fontWeight: '500',
  },
  logoutItemPressed: {
    backgroundColor: theme.errorBg,
  },
  logoutText: {
    ...SoftTypography.label,
    fontSize: 14,
    color: theme.error,
    fontWeight: '600',
  },
});
}
