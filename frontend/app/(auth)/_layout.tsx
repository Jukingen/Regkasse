import { Slot, Redirect, useSegments } from 'expo-router';
import React, { useEffect, useMemo, useState } from 'react';
import { StyleSheet, View } from 'react-native';

import { useAuth } from '../../contexts/AuthContext';
import { useSoftTheme } from '../../hooks/useSoftTheme';
import { useVerticalProfileContext } from '../../contexts/VerticalProfileContext';
import {
  hasSeenPosOnboarding,
  shouldSkipPosOnboarding,
} from '../../services/verticalProfiles/posOnboarding';
import { WaveLoader } from '../../src/components/common/WaveLoader';
import {
  needsPosCashRegisterSelection,
  POS_CASH_REGISTER_SELECT_HREF,
} from '../../utils/posCashRegister';
import { isPosAllowedRole } from '../../utils/posRoleGuard';

export default function AuthLayout() {
  const theme = useSoftTheme();
  const gateStyle = useMemo(
    () => [gateLayout.gate, { backgroundColor: theme.bgPrimary }],
    [theme]
  );
  const segments = useSegments();
  const { isAuthenticated, isLoading, user, logout } = useAuth();
  const {
    profileId,
    isLoading: profileLoading,
    source: profileSource,
    error: profileError,
  } = useVerticalProfileContext();
  const [onboardingSeen, setOnboardingSeen] = useState<boolean | null>(null);
  const profileSettled =
    profileSource === 'cache' || profileSource === 'network' || profileError != null;
  const skipOnboarding = profileSettled && shouldSkipPosOnboarding(profileId);

  const isOnLoginScreen = Array.isArray(segments) && (segments as string[]).includes('login');
  const isOnChangePasswordScreen =
    Array.isArray(segments) && (segments as string[]).includes('change-password');
  const isOnLicenseExpiredScreen =
    Array.isArray(segments) && (segments as string[]).includes('license-expired');
  const isOnboardingScreen =
    Array.isArray(segments) && (segments as string[]).includes('onboarding');

  useEffect(() => {
    if (!isAuthenticated || !user) {
      setOnboardingSeen(null);
      return;
    }

    let cancelled = false;
    if (!profileSettled) {
      setOnboardingSeen(null);
      return;
    }

    void hasSeenPosOnboarding(profileId)
      .then((seen) => {
        if (!cancelled) setOnboardingSeen(seen);
      })
      .catch(() => {
        if (!cancelled) setOnboardingSeen(false);
      });
    return () => {
      cancelled = true;
    };
  }, [isAuthenticated, user, profileId, profileSettled]);

  if (isLoading && !isOnLoginScreen && !isOnChangePasswordScreen && !isOnLicenseExpiredScreen) {
    return (
      <View style={gateStyle}>
        <WaveLoader size={32} color={theme.focusRing} />
      </View>
    );
  }

  if (isAuthenticated && user && !isPosAllowedRole(user.role, user.roles)) {
    logout();
    return <Slot />;
  }

  if (isAuthenticated && user?.mustChangePasswordOnNextLogin) {
    if (!isOnChangePasswordScreen) {
      return <Redirect href="/(auth)/change-password" />;
    }
    return <Slot />;
  }

  // Mandant license lockdown screen must stay reachable after session clear / denial.
  if (isOnLicenseExpiredScreen) {
    return <Slot />;
  }

  if (isAuthenticated && user) {
    if (onboardingSeen === null || (!onboardingSeen && !profileSettled && profileLoading)) {
      return (
        <View style={gateStyle}>
          <WaveLoader size={32} color={theme.focusRing} />
        </View>
      );
    }
    if (!onboardingSeen && !skipOnboarding) {
      if (!isOnboardingScreen) {
        return <Redirect href="/(auth)/onboarding" />;
      }
      return <Slot />;
    }
    if (isOnboardingScreen) {
      return <Redirect href="/(tabs)/cash-register" />;
    }
    if (needsPosCashRegisterSelection(user.currentCashRegisterId)) {
      return <Redirect href={POS_CASH_REGISTER_SELECT_HREF} />;
    }
    return <Redirect href="/(tabs)/cash-register" />;
  }

  return <Slot />;
}

const gateLayout = StyleSheet.create({
  gate: {
    flex: 1,
    justifyContent: 'center',
    alignItems: 'center',
  },
});
