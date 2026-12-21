import { LinearGradient } from 'expo-linear-gradient';
import { StatusBar } from 'expo-status-bar';
import { useLocalSearchParams, useRouter } from 'expo-router';
import React, { useState, useCallback, useEffect, useMemo, useRef } from 'react';
import { useTranslation } from 'react-i18next';
import {
  View,
  Text,
  TextInput,
  type TextInputInstance,
  Image,
  StyleSheet,
  Pressable,
  KeyboardAvoidingView,
  Platform,
  Keyboard,
  TouchableWithoutFeedback,
  Dimensions,
  ScrollView,
  Vibration,
} from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { paymentKeyboardAvoidingBehavior } from '../../utils/paymentKeyboard';

import {
  SoftPosUi,
  SoftRadius,
  SoftSpacing,
  SoftTypography,
  type SoftPalette,
} from '../../constants/SoftTheme';
import { useAuth } from '../../contexts/AuthContext';
import { useSoftTheme } from '../../hooks/useSoftTheme';
import { WaveLoader } from '../../src/components/common/WaveLoader';
import { storage } from '../../utils/storage';
import { validateUsername, validatePassword } from '../../utils/validation';

import { normalizeCustomerTenantSlug } from '@/services/customerApp/customerTenantSlug';
import { tenantStorage } from '@/services/tenant/tenantStorage';
import {
  loadPublicPosTenantProfile,
  bootstrapPosTenantSlug,
} from '@/services/verticalProfiles/posTenantBootstrap';
import { loginIndustrySubtitle } from '@/services/verticalProfiles/posOnboarding';
import { getEnvironmentBadge } from '@/shared/config/environmentBadge';
import { getLoginFailure } from '@/utils/loginErrorHandler';
import { loadLicenseLockoutSnapshot } from '@/utils/licenseLockoutSnapshot';

const { height } = Dimensions.get('window');

interface FormErrors {
  loginIdentifier?: string;
  password?: string;
}

const LAST_USERNAME_KEY = 'lastUsername';
const SAVED_LOGIN_IDENTIFIER_KEY = 'savedLoginIdentifier';
const LEGACY_SAVED_USERNAME_KEY = 'savedUsername';

/** Illustrative usernames showing case-insensitive login (AGENTS.md). */
const USERNAME_CASE_EXAMPLES = ['cashier1', 'MANAGER1', 'AdminUser'] as const;

function firstParam(value: string | string[] | undefined): string | null {
  if (typeof value === 'string') return value;
  if (Array.isArray(value)) return value[0] ?? null;
  return null;
}

export default function LoginScreen() {
  const theme = useSoftTheme();
  const colorStyles = useMemo(() => createLoginColorStyles(theme), [theme]);
  const styles = useMemo(() => composeLoginStyles(colorStyles), [colorStyles]);
  const { t } = useTranslation('auth');
  const { t: tProfiles } = useTranslation('verticalProfiles');
  const router = useRouter();
  const { tenant: tenantParam } = useLocalSearchParams<{ tenant?: string | string[] }>();
  const environmentBadge = getEnvironmentBadge();
  const [loginIdentifier, setLoginIdentifier] = useState('');
  const [password, setPassword] = useState('');
  const [errors, setErrors] = useState<FormErrors>({});
  const [error, setError] = useState<string | null>(null);
  const [isLoading, setIsLoading] = useState(false);
  const [isBootstrapping, setIsBootstrapping] = useState(true);
  const [showPassword, setShowPassword] = useState(false);
  const [capsLockOn, setCapsLockOn] = useState(false);
  const [industryLine, setIndustryLine] = useState<string | null>(null);
  const [prefilledTenant, setPrefilledTenant] = useState<string | null>(null);
  const usernameInputRef = useRef<TextInputInstance>(null);
  const passwordInputRef = useRef<TextInputInstance>(null);

  // Auth layout redirects when authenticated. The only network call here is the
  // anonymous public tenant profile used for the industry line.
  const { login, isAuthenticated, isAuthReady } = useAuth();
  const linkedTenant = normalizeCustomerTenantSlug(firstParam(tenantParam));

  useEffect(() => {
    if (!isAuthReady) return;
    setIsBootstrapping(false);
  }, [isAuthReady, isAuthenticated]);

  useEffect(() => {
    if (!isAuthReady || isAuthenticated) return;
    let cancelled = false;

    void (async () => {
      const slug = linkedTenant ?? normalizeCustomerTenantSlug(await tenantStorage.getTenantSlug());
      if (!slug || cancelled) return;
      if (linkedTenant) {
        await bootstrapPosTenantSlug(linkedTenant);
      }
      if (cancelled) return;
      setPrefilledTenant(slug);

      const profile = await loadPublicPosTenantProfile(slug);
      if (cancelled || !profile) return;
      setIndustryLine(
        loginIndustrySubtitle(
          profile.verticalProfileId,
          (key) => tProfiles(key),
          (key, options) => t(key, options)
        )
      );
    })();

    return () => {
      cancelled = true;
    };
  }, [isAuthReady, isAuthenticated, linkedTenant, t, tProfiles]);

  useEffect(() => {
    if (!isAuthReady || isAuthenticated || isBootstrapping) return;
    let cancelled = false;
    void (async () => {
      const snapshot = await loadLicenseLockoutSnapshot();
      if (cancelled || !snapshot) return;
      router.replace('/(auth)/license-expired');
    })();
    return () => {
      cancelled = true;
    };
  }, [isAuthReady, isAuthenticated, isBootstrapping, router]);

  useEffect(() => {
    // Form must be mounted before focusing inputs (bootstrap gate unmounts the fields).
    if (isBootstrapping || !isAuthReady || isAuthenticated) return;

    let cancelled = false;
    let focusTimer: ReturnType<typeof setTimeout> | undefined;
    const loadSavedLoginIdentifier = async () => {
      try {
        const saved =
          (await storage.getItem(LAST_USERNAME_KEY)) ??
          (await storage.getItem(SAVED_LOGIN_IDENTIFIER_KEY)) ??
          (await storage.getItem(LEGACY_SAVED_USERNAME_KEY));
        if (cancelled) return;

        if (saved) {
          setLoginIdentifier(saved);
          // Returning user: skip username, focus password.
          requestAnimationFrame(() => passwordInputRef.current?.focus());
        } else {
          // First visit: auto-focus username after layout settles.
          focusTimer = setTimeout(() => {
            if (!cancelled) usernameInputRef.current?.focus();
          }, 100);
        }

        // One-shot cleanup: remove legacy plaintext password from storage (local only)
        await storage.removeItem('savedPassword');
      } catch {
        if (!cancelled) {
          focusTimer = setTimeout(() => usernameInputRef.current?.focus(), 100);
        }
      }
    };

    void loadSavedLoginIdentifier();
    return () => {
      cancelled = true;
      if (focusTimer) clearTimeout(focusTimer);
    };
  }, [isBootstrapping, isAuthReady, isAuthenticated]);

  // Validate form fields
  const validateForm = useCallback((): boolean => {
    const newErrors: FormErrors = {};

    const identifierResult = validateUsername(loginIdentifier);
    if (!identifierResult.isValid) {
      newErrors.loginIdentifier = identifierResult.message;
    }

    const passwordResult = validatePassword(password);
    if (!passwordResult.isValid) {
      newErrors.password = passwordResult.message;
    }

    setErrors(newErrors);
    return Object.keys(newErrors).length === 0;
  }, [loginIdentifier, password]);

  // Handle login
  const handleLogin = useCallback(async () => {
    if (isLoading) {
      return;
    }

    if (Platform.OS === 'ios' || Platform.OS === 'android') {
      Vibration.vibrate(10);
    }

    Keyboard.dismiss();

    if (!validateForm()) {
      return;
    }

    try {
      setIsLoading(true);
      setErrors({});
      setError(null);
      await login(loginIdentifier, password);

      const trimmed = loginIdentifier.trim();
      await storage.setItem(LAST_USERNAME_KEY, trimmed);
      await storage.setItem(SAVED_LOGIN_IDENTIFIER_KEY, trimmed);
      await storage.removeItem(LEGACY_SAVED_USERNAME_KEY);
    } catch (err: unknown) {
      const { userMessage, technicalMessage, errorCode } = getLoginFailure(err);
      if (__DEV__) {
        console.warn('[Login Technical]', technicalMessage || err);
      }

      if (errorCode === 'LICENSE_ACCESS_DENIED') {
        router.replace('/(auth)/license-expired');
        return;
      }

      setError(userMessage);

      if (errorCode === 'INVALID_CREDENTIALS') {
        setErrors({ loginIdentifier: userMessage });
        setPassword('');
      } else if (errorCode === 'POS_UNAUTHORIZED_USER') {
        setPassword('');
      }
    } finally {
      setIsLoading(false);
    }
  }, [isLoading, loginIdentifier, password, login, validateForm, router]);

  // Handle dismissing keyboard only on mobile (not web)
  const handleDismissKeyboard = useCallback(() => {
    if (Platform.OS !== 'web') {
      Keyboard.dismiss();
    }
  }, []);

  const togglePasswordVisibility = useCallback(() => {
    setShowPassword((prev) => !prev);
  }, []);

  const handlePasswordKeyPress = useCallback(
    ({ nativeEvent }: { nativeEvent: { key: string } }) => {
      // Soft keyboards rarely emit CapsLock; hardware keyboards on native do.
      // Web uses getModifierState via onKeyDown instead (absolute state).
      if (Platform.OS === 'web') return;
      if (nativeEvent.key === 'CapsLock') {
        setCapsLockOn((prev) => !prev);
      }
    },
    []
  );

  /** Web: sync absolute Caps Lock state (avoids toggle desync). */
  const handlePasswordKeyDownWeb = useCallback((event: object) => {
      const e = event as {
        getModifierState?: (key: string) => boolean;
        nativeEvent?: { getModifierState?: (key: string) => boolean };
      };
      const getModifierState = e.getModifierState ?? e.nativeEvent?.getModifierState;
      if (typeof getModifierState === 'function') {
        setCapsLockOn(getModifierState('CapsLock'));
      }
    },
    []
  );

  const handlePasswordBlur = useCallback(() => {
    setCapsLockOn(false);
  }, []);

  // Authenticated users are redirected by `(auth)/_layout`; keep a short bootstrap gate only.
  if (isBootstrapping || !isAuthReady || isAuthenticated) {
    return (
      <View style={[styles.container, styles.bootstrapGate]}>
        <StatusBar style="light" />
        <WaveLoader size={28} color={theme.focusRing} />
      </View>
    );
  }

  return (
    <SafeAreaView style={styles.safeRoot} edges={['top', 'bottom']}>
      <StatusBar style="light" />
      <TouchableWithoutFeedback onPress={handleDismissKeyboard} accessible={false}>
        <KeyboardAvoidingView
          behavior={paymentKeyboardAvoidingBehavior()}
          style={styles.container}>
          {/* Branded gradient header */}
          <LinearGradient
            colors={[theme.gradientStart, theme.gradientMid, theme.gradientEnd]}
            start={{ x: 0, y: 0 }}
            end={{ x: 1, y: 1 }}
            style={styles.gradientHeader}>
            <View
              style={styles.headerContent}
              accessibilityRole="header"
              accessibilityLabel={`${t('brandName')}. ${industryLine ?? t('brandSubtitle')}`}>
              <Image
                source={require('../../assets/images/logo-128.webp')}
                style={styles.logoImage}
                resizeMode="contain"
                accessibilityLabel={t('brandName')}
                accessibilityIgnoresInvertColors
              />
              <Text style={styles.brandText}>{t('brandName')}</Text>
              <Text style={styles.headerSubtitle}>{industryLine ?? t('brandSubtitle')}</Text>
              {prefilledTenant ? (
                <Text style={styles.headerTenant}>{t('tenantPrefilled', { slug: prefilledTenant })}</Text>
              ) : null}
              <View style={styles.headerDivider} />
              {__DEV__ && environmentBadge.text ? (
                <View
                  style={styles.devBadge}
                  accessibilityRole="text"
                  accessibilityLabel={environmentBadge.text}>
                  <Text style={styles.devBadgeText}>{environmentBadge.text}</Text>
                </View>
              ) : null}
            </View>
          </LinearGradient>

          {/* White Bottom Section — form submit is the only API call from this screen */}
          <ScrollView
            style={styles.formSection}
            contentContainerStyle={styles.formContainer}
            keyboardShouldPersistTaps="handled"
            keyboardDismissMode="on-drag"
            showsVerticalScrollIndicator={false}
            bounces={false}>
            <Text style={styles.loginTitle}>{t('loginTitle')}</Text>

            {error && (
              <View style={styles.errorContainer}>
                <Text style={styles.errorBannerText}>❌ {error}</Text>
              </View>
            )}

            {/* Email or username */}
            <View style={styles.inputContainer}>
              <TextInput
                ref={usernameInputRef}
                style={styles.input}
                placeholder={t('loginIdentifierPlaceholder')}
                placeholderTextColor={theme.textSecondary}
                value={loginIdentifier}
                onChangeText={(text) => {
                  setLoginIdentifier(text);
                  setError(null);
                  setErrors((prev) => ({ ...prev, loginIdentifier: undefined }));
                }}
                autoCapitalize="none"
                autoCorrect={false}
                autoComplete="username"
                textContentType="username"
                accessibilityLabel={t('loginIdentifierPlaceholder')}
                editable={!isLoading}
                returnKeyType="next"
                blurOnSubmit={false}
                onSubmitEditing={() => passwordInputRef.current?.focus()}
              />
              <View style={styles.inputLine} />
              {errors.loginIdentifier && (
                <Text style={styles.errorText}>{errors.loginIdentifier}</Text>
              )}
              <View
                style={styles.hintContainer}
                accessibilityRole="text"
                accessibilityLabel={t('loginIdentifierCaseHint')}>
                <Text style={styles.hintMark} accessibilityElementsHidden>
                  i
                </Text>
                <Text style={styles.hintText}>{t('loginIdentifierCaseHint')}</Text>
              </View>
              <View style={styles.exampleContainer}>
                <Text style={styles.exampleLabel}>{t('loginIdentifierExampleLabel')}</Text>
                <View style={styles.exampleValues}>
                  {USERNAME_CASE_EXAMPLES.map((example) => (
                    <View key={example} style={styles.exampleTag}>
                      <Text style={styles.exampleTagText}>{example}</Text>
                    </View>
                  ))}
                </View>
                <Text style={styles.exampleNote}>{t('loginIdentifierExampleNote')}</Text>
              </View>
            </View>

            {/* Password Input */}
            <View style={styles.inputContainer}>
              <View style={styles.passwordRow}>
                <TextInput
                  ref={passwordInputRef}
                  style={[styles.input, styles.passwordInput]}
                  placeholder={t('passwordPlaceholder')}
                  placeholderTextColor={theme.textSecondary}
                  value={password}
                  onChangeText={(text) => {
                    setPassword(text);
                    setError(null);
                    setErrors((prev) => ({ ...prev, password: undefined }));
                  }}
                  secureTextEntry={!showPassword}
                  autoCapitalize="none"
                  autoCorrect={false}
                  autoComplete="current-password"
                  textContentType="password"
                  accessibilityLabel={t('password')}
                  editable={!isLoading}
                  returnKeyType="go"
                  enablesReturnKeyAutomatically
                  onSubmitEditing={() => {
                    void handleLogin();
                  }}
                  onKeyPress={handlePasswordKeyPress}
                  onBlur={handlePasswordBlur}
                  {...(Platform.OS === 'web'
                    ? {
                        // RN Web: absolute Caps Lock via DOM KeyboardEvent
                        onKeyDown: handlePasswordKeyDownWeb,
                      }
                    : {})}
                />
                <Pressable
                  style={({ pressed }) => [styles.eyeButton, pressed && styles.eyeButtonPressed]}
                  onPress={togglePasswordVisibility}
                  hitSlop={{ top: 10, bottom: 10, left: 10, right: 10 }}
                  accessibilityRole="button"
                  accessibilityLabel={showPassword ? t('hidePassword') : t('showPassword')}
                  disabled={isLoading}>
                  <Text style={styles.eyeMark} accessibilityElementsHidden>
                    {showPassword ? '–' : 'o'}
                  </Text>
                </Pressable>
              </View>
              <View style={styles.inputLine} />
              {capsLockOn && (
                <View
                  style={styles.capsLockWarning}
                  accessibilityRole="alert"
                  accessibilityLiveRegion="polite">
                  <Text style={styles.capsLockText}>⚠️ {t('capsLockOn')}</Text>
                </View>
              )}
              {errors.password && <Text style={styles.errorText}>{errors.password}</Text>}
            </View>

            {/* Login Button */}
            <Pressable
              style={({ pressed }) => [
                styles.loginButton,
                pressed && !isLoading && styles.loginButtonPressed,
                isLoading && styles.loginButtonDisabled,
              ]}
              onPress={() => {
                void handleLogin();
              }}
              disabled={isLoading}
              accessibilityRole="button"
              accessibilityState={{ disabled: isLoading, busy: isLoading }}
              accessibilityLabel={isLoading ? t('loginButtonLoading') : t('loginButton')}>
              {({ pressed }) =>
                isLoading ? (
                  <View style={styles.loadingContainer}>
                    <WaveLoader size={18} color={theme.focusRing} />
                    <Text style={[styles.loginButtonText, styles.loginButtonLoadingText]}>
                      {t('loginButtonLoading')}
                    </Text>
                  </View>
                ) : (
                  <Text style={[styles.loginButtonText, pressed && styles.loginButtonTextPressed]}>
                    {t('loginButton')}
                  </Text>
                )
              }
            </Pressable>

            {/* Footer Text */}
            <Text style={styles.footerText}>{t('signinHint')}</Text>
          </ScrollView>
        </KeyboardAvoidingView>
      </TouchableWithoutFeedback>
    </SafeAreaView>
  );
}

/** Layout only. Colors are applied in `createLoginColorStyles`. */
const layoutStyles = StyleSheet.create({
  safeRoot: { flex: 1 },
  container: { flex: 1 },
  bootstrapGate: {
    justifyContent: 'center',
    alignItems: 'center',
  },
  gradientHeader: {
    height: height * 0.35,
    justifyContent: 'center',
    alignItems: 'center',
    borderBottomLeftRadius: SoftRadius.xxl,
    borderBottomRightRadius: SoftRadius.xxl,
  },
  headerContent: {
    alignItems: 'center',
    paddingHorizontal: SoftSpacing.lg,
  },
  logoImage: {
    width: 60,
    height: 60,
    marginBottom: SoftSpacing.sm,
    borderRadius: SoftRadius.lg,
  },
  brandText: {
    ...SoftTypography.h1,
  },
  headerSubtitle: {
    ...SoftTypography.label,
    marginTop: 6,
  },
  headerTenant: {
    ...SoftTypography.label,
    fontWeight: '600',
    marginTop: SoftSpacing.sm,
  },
  headerDivider: {
    width: 56,
    height: 3,
    borderRadius: 2,
    marginTop: 14,
  },
  devBadge: {
    paddingHorizontal: 10,
    paddingVertical: 3,
    borderRadius: SoftRadius.sm,
    marginTop: SoftSpacing.sm,
  },
  devBadgeText: {
    ...SoftTypography.caption,
    fontWeight: '600',
  },
  formSection: { flex: 1 },
  formContainer: {
    flexGrow: 1,
    paddingHorizontal: SoftSpacing.xxl,
    paddingTop: SoftSpacing.xxl,
    paddingBottom: SoftSpacing.xl,
    alignItems: 'center',
  },
  loginTitle: {
    ...SoftTypography.h1,
    marginBottom: SoftSpacing.xxl,
  },
  inputContainer: {
    width: '100%',
    marginBottom: SoftSpacing.lg,
  },
  input: {
    ...SoftTypography.body,
    paddingVertical: 12,
    letterSpacing: 1,
  },
  passwordRow: {
    width: '100%',
    flexDirection: 'row',
    alignItems: 'center',
  },
  passwordInput: {
    flex: 1,
    paddingRight: SoftSpacing.sm,
  },
  eyeButton: {
    minWidth: SoftPosUi.touchTargetMin,
    minHeight: SoftPosUi.touchTargetMin,
    justifyContent: 'center',
    alignItems: 'center',
  },
  eyeButtonPressed: {
    opacity: 0.6,
  },
  inputLine: { height: 1 },
  capsLockWarning: {
    marginTop: SoftSpacing.sm,
    paddingVertical: SoftSpacing.sm,
    paddingHorizontal: 12,
    borderRadius: SoftRadius.sm,
    borderWidth: 1,
  },
  capsLockText: {
    ...SoftTypography.caption,
  },
  errorContainer: {
    width: '100%',
    borderWidth: 1,
    borderRadius: SoftRadius.sm,
    paddingVertical: 12,
    paddingHorizontal: SoftSpacing.md,
    marginTop: 12,
  },
  errorBannerText: {
    ...SoftTypography.bodySmall,
    textAlign: 'center',
  },
  errorText: {
    ...SoftTypography.caption,
    marginTop: 6,
  },
  hintContainer: {
    flexDirection: 'row',
    alignItems: 'center',
    borderRadius: SoftRadius.sm,
    paddingHorizontal: 12,
    paddingVertical: SoftSpacing.sm,
    marginTop: 10,
    marginBottom: 10,
  },
  hintMark: {
    width: 18,
    marginRight: SoftSpacing.sm,
    textAlign: 'center',
    ...SoftTypography.priceSmall,
    fontWeight: '700',
  },
  eyeMark: {
    width: 22,
    textAlign: 'center',
    ...SoftTypography.h3,
  },
  hintText: {
    flex: 1,
    ...SoftTypography.bodySmall,
  },
  exampleContainer: {
    borderRadius: SoftRadius.sm,
    padding: 12,
    borderWidth: 1,
    borderStyle: 'dashed',
  },
  exampleLabel: {
    ...SoftTypography.caption,
    marginBottom: 6,
  },
  exampleValues: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: SoftSpacing.sm,
  },
  exampleTag: {
    borderRadius: SoftRadius.sm,
    paddingHorizontal: 10,
    paddingVertical: SoftSpacing.xs,
  },
  exampleTagText: {
    ...SoftTypography.caption,
    fontFamily: 'monospace',
  },
  exampleNote: {
    ...SoftTypography.caption,
    marginTop: SoftSpacing.sm,
  },
  loginButton: {
    minWidth: 180,
    minHeight: SoftPosUi.touchTargetComfortable,
    height: 50,
    paddingHorizontal: SoftSpacing.lg,
    borderRadius: SoftRadius.full,
    borderWidth: 1.5,
    justifyContent: 'center',
    alignItems: 'center',
    marginTop: 20,
    backgroundColor: 'transparent',
  },
  loginButtonPressed: {
    opacity: 0.92,
    transform: [{ scale: 0.98 }],
  },
  loginButtonDisabled: {
    opacity: 0.85,
  },
  loginButtonText: {
    ...SoftTypography.h3,
    fontWeight: '500',
    letterSpacing: 1,
  },
  loginButtonLoadingText: {
    letterSpacing: 0.5,
  },
  loadingContainer: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: 10,
  },
  footerText: {
    ...SoftTypography.bodySmall,
    marginTop: SoftSpacing.md,
    letterSpacing: 0.5,
  },
});

function createLoginColorStyles(theme: SoftPalette) {
  return StyleSheet.create({
    safeRoot: { backgroundColor: theme.bgCard },
    container: { backgroundColor: theme.bgCard },
    bootstrapGate: { backgroundColor: theme.bgPrimary },
    brandText: { color: theme.textInverse },
    headerSubtitle: { color: theme.textInverseMuted },
    headerTenant: { color: theme.textInverseMuted },
    headerDivider: { backgroundColor: theme.textInverseMuted },
    devBadge: { backgroundColor: theme.warningBg },
    devBadgeText: { color: theme.warningText },
    formSection: { backgroundColor: theme.bgCard },
    loginTitle: { color: theme.textPrimary },
    input: { color: theme.textPrimary },
    inputLine: { backgroundColor: theme.border },
    capsLockWarning: {
      backgroundColor: theme.warningBg,
      borderColor: theme.warningText,
    },
    capsLockText: { color: theme.warningText },
    errorContainer: {
      backgroundColor: theme.errorBg,
      borderColor: theme.errorText,
    },
    errorBannerText: { color: theme.errorText },
    errorText: { color: theme.errorText },
    hintContainer: { backgroundColor: theme.bgSecondary },
    hintMark: { color: theme.textSecondary },
    eyeMark: { color: theme.textSecondary },
    hintText: { color: theme.textSecondary },
    exampleContainer: {
      backgroundColor: theme.bgSecondary,
      borderColor: theme.border,
    },
    exampleLabel: { color: theme.textMuted },
    exampleTag: { backgroundColor: theme.borderLight },
    exampleTagText: { color: theme.textPrimary },
    exampleNote: { color: theme.successText },
    loginButton: { borderColor: theme.textPrimary },
    loginButtonPressed: { backgroundColor: theme.textPrimary },
    loginButtonDisabled: {
      borderColor: theme.border,
      backgroundColor: theme.bgSecondary,
    },
    loginButtonText: { color: theme.textPrimary },
    loginButtonTextPressed: { color: theme.textInverse },
    loginButtonLoadingText: { color: theme.textMuted },
    footerText: { color: theme.textMuted },
  });
}

type LoginColorStyles = ReturnType<typeof createLoginColorStyles>;

function composeLoginStyles(colorStyles: LoginColorStyles) {
  return {
    safeRoot: [layoutStyles.safeRoot, colorStyles.safeRoot],
    container: [layoutStyles.container, colorStyles.container],
    bootstrapGate: [layoutStyles.bootstrapGate, colorStyles.bootstrapGate],
    gradientHeader: layoutStyles.gradientHeader,
    headerContent: layoutStyles.headerContent,
    logoImage: layoutStyles.logoImage,
    brandText: [layoutStyles.brandText, colorStyles.brandText],
    headerSubtitle: [layoutStyles.headerSubtitle, colorStyles.headerSubtitle],
    headerTenant: [layoutStyles.headerTenant, colorStyles.headerTenant],
    headerDivider: [layoutStyles.headerDivider, colorStyles.headerDivider],
    devBadge: [layoutStyles.devBadge, colorStyles.devBadge],
    devBadgeText: [layoutStyles.devBadgeText, colorStyles.devBadgeText],
    formSection: [layoutStyles.formSection, colorStyles.formSection],
    formContainer: layoutStyles.formContainer,
    loginTitle: [layoutStyles.loginTitle, colorStyles.loginTitle],
    inputContainer: layoutStyles.inputContainer,
    input: [layoutStyles.input, colorStyles.input],
    passwordRow: layoutStyles.passwordRow,
    passwordInput: layoutStyles.passwordInput,
    eyeButton: layoutStyles.eyeButton,
    eyeButtonPressed: layoutStyles.eyeButtonPressed,
    inputLine: [layoutStyles.inputLine, colorStyles.inputLine],
    capsLockWarning: [layoutStyles.capsLockWarning, colorStyles.capsLockWarning],
    capsLockText: [layoutStyles.capsLockText, colorStyles.capsLockText],
    errorContainer: [layoutStyles.errorContainer, colorStyles.errorContainer],
    errorBannerText: [layoutStyles.errorBannerText, colorStyles.errorBannerText],
    errorText: [layoutStyles.errorText, colorStyles.errorText],
    hintContainer: [layoutStyles.hintContainer, colorStyles.hintContainer],
    hintMark: [layoutStyles.hintMark, colorStyles.hintMark],
    eyeMark: [layoutStyles.eyeMark, colorStyles.eyeMark],
    hintText: [layoutStyles.hintText, colorStyles.hintText],
    exampleContainer: [layoutStyles.exampleContainer, colorStyles.exampleContainer],
    exampleLabel: [layoutStyles.exampleLabel, colorStyles.exampleLabel],
    exampleValues: layoutStyles.exampleValues,
    exampleTag: [layoutStyles.exampleTag, colorStyles.exampleTag],
    exampleTagText: [layoutStyles.exampleTagText, colorStyles.exampleTagText],
    exampleNote: [layoutStyles.exampleNote, colorStyles.exampleNote],
    loginButton: [layoutStyles.loginButton, colorStyles.loginButton],
    loginButtonPressed: [layoutStyles.loginButtonPressed, colorStyles.loginButtonPressed],
    loginButtonDisabled: [layoutStyles.loginButtonDisabled, colorStyles.loginButtonDisabled],
    loginButtonText: [layoutStyles.loginButtonText, colorStyles.loginButtonText],
    loginButtonTextPressed: colorStyles.loginButtonTextPressed,
    loginButtonLoadingText: [
      layoutStyles.loginButtonLoadingText,
      colorStyles.loginButtonLoadingText,
    ],
    loadingContainer: layoutStyles.loadingContainer,
    footerText: [layoutStyles.footerText, colorStyles.footerText],
  };
}
