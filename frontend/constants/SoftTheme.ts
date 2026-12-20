// Soft Minimal Design System – POS mini design system
// Single source for spacing (8px base), typography, semantic colors, radius, shadow, state.

import { TextStyle, ViewStyle } from 'react-native';

import { createShadowStyle } from '../utils/shadowUtils';

/**
 * Focus ring. Non-text UI contrast (WCAG 1.4.11) needs >= 3:1.
 * Light `#0A7EA4` on `#FAF8F5` is 4.37:1. Dark `#7EB6D4` on `#1A1815` is 8.04:1
 * and on `#2D2823` is 6.62:1.
 */
const FOCUS_RING_LIGHT = '#0A7EA4';
const FOCUS_RING_DARK = '#7EB6D4';

// -------------------------
// MOTION (duration for animations – ease-out feel, no excessive animation)
// -------------------------
export const SoftMotion = {
  /** Micro feedback: 150–220ms range for snappy feel */
  micro: 180,
  /** Quick feedback: press, toggle */
  fast: 200,
  /** In/out: toast, modal */
  normal: 300,
} as const;

// -------------------------
// ELEVATION (align with SoftShadows)
// -------------------------
export const SoftElevation = {
  flat: 0,
  raised: 1,
  card: 3,
  overlay: 6,
} as const;

// -------------------------
// STATE (consistent pressed/disabled/focus behaviour)
// -------------------------
export const SoftState = {
  /** Pressable default – no change */
  default: {} as ViewStyle,
  /** Pressed: subtle feedback */
  pressed: { opacity: 0.92 } as ViewStyle,
  /** Pressed with scale (buttons, chips) */
  pressedScale: { opacity: 0.92, transform: [{ scale: 0.99 }] } as ViewStyle,
  /** Disabled */
  disabled: { opacity: 0.5 } as ViewStyle,
  /** Selected – use component semantic (e.g. accent bg) */
  selected: {} as ViewStyle,
  /** Focus-visible: keyboard/screen reader focus ring (WCAG 2.4.7) */
  focusVisible: { borderWidth: 2, borderColor: FOCUS_RING_LIGHT } as ViewStyle,
};

export type SoftPalette = {
  bgPrimary: string;
  bgSecondary: string;
  bgCard: string;
  bgAccent: string;
  textPrimary: string;
  textSecondary: string;
  textMuted: string;
  textInverse: string;
  textInverseMuted: string;
  accent: string;
  accentLight: string;
  accentDark: string;
  /** Accent as text/icon. Light uses mocha; dark uses the light gold so contrast stays >= 4.5:1. */
  accentText: string;
  success: string;
  successBg: string;
  successText: string;
  error: string;
  errorBg: string;
  errorText: string;
  warning: string;
  warningBg: string;
  warningText: string;
  info: string;
  infoBg: string;
  infoText: string;
  focusRing: string;
  border: string;
  borderLight: string;
  divider: string;
  overlay: string;
  /** Header wash. Stops stay dark enough for `textInverse` (>= 4.5:1). */
  gradientStart: string;
  gradientMid: string;
  gradientEnd: string;
};

// -------------------------
// COLOR PALETTE
// -------------------------
/**
 * Light palette. Fill colors (`accent`, `success`, `error`, `warning`, `info`) stay
 * as they are so existing sales screens do not reskin. Those fills fail 4.5:1 as
 * text on `bgPrimary` (accent 2.12, error 2.68, success 2.20, warning 1.71, info 2.41).
 * Use `*Text` / `accentDark` for text and icons. Measured pairs:
 * textPrimary/bgPrimary 11.75, textSecondary/bgCard 7.52, textMuted/bgPrimary 5.63,
 * accentDark/bgPrimary 5.42, errorText/bgPrimary 6.86, successText/bgPrimary 6.03.
 */
export const SoftColorsLight = {
  bgPrimary: '#FAF8F5',
  bgSecondary: '#F5F0EB',
  bgCard: '#FFFFFF',
  bgAccent: '#FFF9F5',

  textPrimary: '#3D3229',
  textSecondary: '#5C534A',
  textMuted: '#6B625A',
  textInverse: '#FFFFFF',
  textInverseMuted: 'rgba(255, 255, 255, 0.92)',

  accent: '#C8A87C',
  accentLight: '#E8D5B5',
  accentDark: '#7A6244',
  accentText: '#7A6244',

  success: '#7DB87D',
  successBg: '#F0F7F0',
  successText: '#2F6B3A',
  error: '#D4847C',
  errorBg: '#FDF5F4',
  errorText: '#8F3D36',
  warning: '#E5B97D',
  warningBg: '#FFF8EE',
  warningText: '#7A5420',
  info: '#8BA4C4',
  infoBg: '#F5F8FB',
  infoText: '#2C4A6E',

  focusRing: FOCUS_RING_LIGHT,

  border: '#E8E2DB',
  borderLight: '#F2EDE7',
  divider: 'rgba(61, 50, 41, 0.06)',

  overlay: 'rgba(61, 50, 41, 0.4)',

  // White on these stops: 5.74 / 7.12 / 5.74. `accent` (#C8A87C) is 2.25 with white.
  gradientStart: '#7A6244',
  gradientMid: '#6B5438',
  gradientEnd: '#7A6244',
} as const satisfies SoftPalette;

/**
 * Dark palette. Same keys. Text and status colors are tuned for WCAG AA on
 * `bgPrimary` `#1A1815` and `bgCard` `#2D2823`:
 * textPrimary/bgPrimary 15.65, textSecondary/bgCard 6.75, textMuted/bgCard 5.18
 * (`#8A8078` was 3.78 on the card, so muted is `#A39890`),
 * accent/bgPrimary 9.30, error/bgPrimary 8.88, success/bgPrimary 12.07.
 * `accentDark` stays mocha so white header text stays 5.74:1.
 */
export const SoftColorsDark = {
  bgPrimary: '#1A1815',
  bgSecondary: '#24201C',
  bgCard: '#2D2823',
  bgAccent: '#24201C',

  textPrimary: '#F5F0EB',
  textSecondary: '#B8AFA5',
  textMuted: '#A39890',
  textInverse: '#FFFFFF',
  textInverseMuted: 'rgba(255, 255, 255, 0.92)',

  accent: '#D4B88A',
  accentLight: '#3D3428',
  accentDark: '#7A6244',
  accentText: '#D4B88A',

  success: '#B7E0B0',
  successBg: '#1E2A1E',
  successText: '#B7E0B0',
  error: '#E7A8A2',
  errorBg: '#2A1E1C',
  errorText: '#E7A8A2',
  warning: '#E7C98A',
  warningBg: '#2A2418',
  warningText: '#E7C98A',
  info: '#A9C4DE',
  infoBg: '#1C242C',
  infoText: '#A9C4DE',

  focusRing: FOCUS_RING_DARK,

  border: '#7A7168',
  borderLight: '#5C534A',
  divider: 'rgba(245, 240, 235, 0.12)',

  overlay: 'rgba(0, 0, 0, 0.62)',

  gradientStart: '#7A6244',
  gradientMid: '#6B5438',
  gradientEnd: '#7A6244',
} as const satisfies SoftPalette;

/** Light palette. Existing call sites keep `SoftColors.*`. */
export const SoftColors = SoftColorsLight;

/**
 * POS device tokens shared by light and dark.
 * Receipt face is OCR-A/B. Runtime loading and the web Courier stack live in
 * `constants/fonts.ts` (`RECEIPT_FONT_FAMILY`); this token does not import that
 * module, so the font file is not pulled into every screen.
 */
export const SoftPosUi = {
  touchTargetMin: 44,
  touchTargetComfortable: 48,
  receiptFontFamily: 'OCRA-B',
  receiptFontFallback: 'Courier',
  statusIndicatorSize: 12,
  focusRingWidth: 2,
  focusRingColor: FOCUS_RING_LIGHT,
} as const;

// -------------------------
// SPACING (8px base – use multiples for consistency)
// -------------------------
export const SoftSpacing = {
  xs: 4,
  sm: 8,
  md: 16,
  lg: 24,
  xl: 32,
  xxl: 40,
};
/** 8px-based scale for layout (1=8px, 2=16px, …). Prefer for new UI. */
export const Space8 = {
  1: 8,
  2: 16,
  3: 24,
  4: 32,
  5: 40,
  6: 48,
} as const;

// -------------------------
// BORDER RADIUS
// -------------------------
export const SoftRadius = {
  sm: 8,
  md: 12,
  lg: 16,
  xl: 20,
  xxl: 28,
  full: 9999,
};

// -------------------------
// SHADOWS (refined, low clutter) — web uses boxShadow (RNW deprecates shadow*)
// -------------------------
export const SoftShadows = {
  sm: createShadowStyle('#3D3229', { width: 0, height: 1 }, 0.03, 4, 1),
  md: createShadowStyle('#3D3229', { width: 0, height: 2 }, 0.05, 8, 3),
  lg: createShadowStyle('#3D3229', { width: 0, height: 4 }, 0.06, 16, 6),
};

// -------------------------
// TYPOGRAPHY (clear hierarchy: page > section > body > label > caption)
// -------------------------
export const SoftTypography = {
  // Page / screen title
  h1: {
    fontSize: 24,
    fontWeight: '700' as const,
    letterSpacing: -0.5,
    lineHeight: 30,
  } as TextStyle,
  // Section title (e.g. "Tisch wählen", "Kategorien")
  h2: {
    fontSize: 18,
    fontWeight: '600' as const,
    letterSpacing: -0.2,
    lineHeight: 24,
  } as TextStyle,
  // Card/list title
  h3: { fontSize: 16, fontWeight: '600' as const, letterSpacing: 0 } as TextStyle,

  body: { fontSize: 15, fontWeight: '400' as const, lineHeight: 22 } as TextStyle,
  bodySmall: { fontSize: 13, fontWeight: '400' as const, lineHeight: 18 } as TextStyle,

  label: { fontSize: 13, fontWeight: '500' as const, letterSpacing: 0.3 } as TextStyle,
  /** Min 12px – do not use smaller for secondary text (readability) */
  caption: { fontSize: 12, fontWeight: '400' as const, letterSpacing: 0.2 } as TextStyle,

  price: { fontSize: 16, fontWeight: '700' as const } as TextStyle,
  priceSmall: { fontSize: 14, fontWeight: '600' as const } as TextStyle,
  /** Critical data: total, main price – stronger emphasis */
  priceTotal: { fontSize: 20, fontWeight: '800' as const, letterSpacing: -0.3 } as TextStyle,
};

/** Minimum font size for any secondary/caption text on POS. */
export const MIN_FONT_SIZE_SECONDARY = 12;

// -------------------------
// PRICE PRESENTATION (which typography for which context)
// -------------------------
export const PricePresentation = {
  /** Inline in list/card */
  inline: 'priceSmall' as const,
  /** Row total, line total */
  row: 'price' as const,
  /** Grand total, summary total */
  total: 'priceTotal' as const,
};
