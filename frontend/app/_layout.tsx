import { GestureHandlerRootView } from 'react-native-gesture-handler';
import { enableFreeze, enableScreens } from 'react-native-screens';

import 'intl-pluralrules';
import '../src/config/devFlags';
import { useFonts } from 'expo-font';
import { Stack } from 'expo-router';
import * as SplashScreen from 'expo-splash-screen';
import { StatusBar } from 'expo-status-bar';
import React from 'react';
import { Platform, StyleSheet, View } from 'react-native';
import { SafeAreaProvider, initialWindowMetrics } from 'react-native-safe-area-context';

import { useDeepLinkNavigation } from '../hooks/useDeepLinkNavigation';
import { useMemoryMonitor } from '../hooks/useMemoryOptimization';
import { ErrorBoundary } from '../components/ErrorBoundary';
import { LicenseExpiryNotificationBridge } from '../components/LicenseExpiryNotificationBridge';
import { ThemedStatusBar } from '../components/ThemedStatusBar';
import { ThemedSystemUI } from '../components/ThemedSystemUI';
import { CUSTOM_FONT_MAP } from '../constants/fonts';
import { AppStateProvider } from '../contexts/AppStateContext';
import { AuthProvider } from '../contexts/AuthContext';
import { CartProvider } from '../contexts/CartContext';
import { DevelopmentModeProvider } from '../contexts/DevelopmentModeContext';
import { LicenseStatusProvider } from '../contexts/LicenseStatusContext';
import { MandantLicenseWarningProvider } from '../contexts/MandantLicenseWarningContext';
import { MaintenanceProvider } from '../contexts/MaintenanceContext';
import { NotificationProvider } from '../contexts/NotificationContext';
import { PosStatusOverviewProvider } from '../contexts/PosStatusOverviewContext';
import { SystemProvider } from '../contexts/SystemContext';
import { ThemeProvider } from '../contexts/ThemeContext';
import { FeatureFlagProvider } from '../contexts/FeatureFlagContext';
import { VerticalProfileProvider } from '../contexts/VerticalProfileContext';
import { MobileServiceJobProvider } from '../contexts/MobileServiceJobContext';
import { TaxiTripProvider } from '../contexts/TaxiTripContext';
import { ImeiSelectionProvider } from '../contexts/ImeiSelectionContext';
import { PosPinActiveRibbon } from '../components/PosPinActiveRibbon';
import { PosPinProvider } from '../contexts/PosPinContext';
import { i18nReady } from '../i18n';
import { WaveLoader } from '../src/components/common/WaveLoader';
import { OfflineSyncService } from '../services/offline/offlineSyncService';
import { clearLegacyTenantSwitcherCache } from '../services/tenant/clearLegacyTenantSwitcherCache';
import { initPosSentry } from '../src/monitoring/initPosSentry';
import { safeLog } from '../utils/loggingUtils';
import { applyPosWebDocument } from '../utils/posWebDocument';

initPosSentry();

// Native screen containers + freeze inactive routes (react-native-screens / Expo Router).
// Must run before navigators mount — module scope of the root layout.
enableScreens(true);
enableFreeze(true);

// Keep native splash visible until i18n + fonts (and root tree) are ready.
// Call in module scope so it runs before React mounts (too late inside effects).
void SplashScreen.preventAutoHideAsync().catch(() => {
  // Native splash may already be hidden (web / unsupported); ignore.
});

try {
  SplashScreen.setOptions({
    duration: 400,
    fade: true,
  });
} catch {
  // setOptions is native-only; ignore on web / unsupported runtimes.
}

// Hide OS status bar while the splash screen is covering the UI.
try {
  StatusBar.setHidden(true);
} catch {
  // Web / unsupported; ignore.
}

safeLog('🚀 ROOT LAYOUT: Module loaded successfully');

/** Deep links read auth state, so this must render under AuthProvider. */
function DeepLinkNavigationBridge() {
  useDeepLinkNavigation();
  return null;
}

export default function RootLayout() {
  React.useLayoutEffect(() => {
    if (Platform.OS !== 'web' || typeof document === 'undefined') return;
    applyPosWebDocument();
  }, []);

  const [isI18nReady, setIsI18nReady] = React.useState(false);
  const [fontsLoaded, fontError] = useFonts(CUSTOM_FONT_MAP);

  // Memory kullanımını izle
  useMemoryMonitor();

  React.useEffect(() => {
    let mounted = true;
    void i18nReady.finally(() => {
      if (mounted) setIsI18nReady(true);
    });
    return () => {
      mounted = false;
    };
  }, []);

  // Proceed even if a font fails so the app is not stuck on splash; styles use fallbacks.
  const fontsReady = fontsLoaded || fontError != null;
  const isAppReady = isI18nReady && fontsReady;

  React.useEffect(() => {
    if (fontError) {
      console.warn('[fonts] Custom font load failed; using fallback faces.', fontError);
    }
  }, [fontError]);

  React.useEffect(() => {
    if (!isAppReady) return;
    SplashScreen.hide();
    try {
      StatusBar.setHidden(false, 'fade');
    } catch {
      // Web / unsupported; ignore.
    }
  }, [isAppReady]);

  React.useEffect(() => {
    void clearLegacyTenantSwitcherCache();
  }, []);

  React.useEffect(() => {
    OfflineSyncService.getInstance();
  }, []);

  React.useEffect(() => {
    safeLog('🌳 ROOT LAYOUT: Mounted');
    return () => {
      safeLog('🌳 ROOT LAYOUT: Unmounted');
    };
  }, []);

  // Always mount the navigator + AuthProvider on first render.
  // Returning null here left web as a blank white screen (no native splash)
  // and skipped AUTH INIT because AuthProvider never mounted.
  return (
    <GestureHandlerRootView style={{ flex: 1 }}>
      <ErrorBoundary>
        <SafeAreaProvider initialMetrics={initialWindowMetrics}>
          <NotificationProvider>
          <AuthProvider>
            <DeepLinkNavigationBridge />
            <VerticalProfileProvider>
            <FeatureFlagProvider>
              <TaxiTripProvider>
              <MobileServiceJobProvider>
              <ImeiSelectionProvider>
              <PosStatusOverviewProvider>
                <LicenseStatusProvider>
                  <MandantLicenseWarningProvider>
                    <LicenseExpiryNotificationBridge />
                    <MaintenanceProvider>
                    <SystemProvider>
                      <ThemeProvider>
                        <PosPinProvider>
                        <AppStateProvider>
                          <CartProvider>
                            <DevelopmentModeProvider>
                              <View style={styles.appShell}>
                              <Stack
                              screenOptions={{
                                headerShown: false,
                                // With enableFreeze(true) above, inactive routes suspend (native iOS/Android).
                                freezeOnBlur: true,
                              }}>
                              <Stack.Screen name="index" />
                              <Stack.Screen name="(auth)" />
                              <Stack.Screen name="(tabs)" />
                              <Stack.Screen name="(screens)" />
                              <Stack.Screen name="customer" />
                              <Stack.Screen name="tenant/[slug]" />
                              <Stack.Screen name="order-tracker" />
                              <Stack.Screen name="online-payment/callback" />
                            </Stack>
                              <ThemedStatusBar />
                              <ThemedSystemUI />
                              <PosPinActiveRibbon />
                              </View>
                            </DevelopmentModeProvider>
                          </CartProvider>
                        </AppStateProvider>
                        </PosPinProvider>
                      </ThemeProvider>
                    </SystemProvider>
                    </MaintenanceProvider>
                  </MandantLicenseWarningProvider>
                </LicenseStatusProvider>
              </PosStatusOverviewProvider>
              </ImeiSelectionProvider>
              </MobileServiceJobProvider>
              </TaxiTripProvider>
            </FeatureFlagProvider>
            </VerticalProfileProvider>
          </AuthProvider>
          </NotificationProvider>
          {!isAppReady ? (
            <View style={styles.bootOverlay} pointerEvents="none">
              <WaveLoader size={32} color="#007AFF" />
            </View>
          ) : null}
        </SafeAreaProvider>
      </ErrorBoundary>
    </GestureHandlerRootView>
  );
}

const styles = StyleSheet.create({
  appShell: {
    flex: 1,
  },
  bootOverlay: {
    ...StyleSheet.absoluteFill,
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: '#F5F5F5',
  },
});
