import React from 'react';
import { StyleSheet, View } from 'react-native';

import { SoftColors } from '../constants/SoftTheme';
import { usePosPin } from '../contexts/PosPinContext';
import {
  POS_FEATURE_FLAG_ENABLE_PIN_OVERRIDE,
  useFeatureFlag,
} from '../hooks/useFeatureFlag';

export function PosPinActiveRibbon() {
  const { isOverrideActive } = usePosPin();
  const pinOverrideEnabled = useFeatureFlag(POS_FEATURE_FLAG_ENABLE_PIN_OVERRIDE);
  if (!pinOverrideEnabled || !isOverrideActive) return null;

  return (
    <View
      pointerEvents="none"
      accessibilityElementsHidden
      importantForAccessibility="no-hide-descendants"
      style={styles.ribbon}
      testID="pos-pin-active-ribbon"
    />
  );
}

const styles = StyleSheet.create({
  ribbon: {
    position: 'absolute',
    left: 0,
    top: 0,
    bottom: 0,
    width: 4,
    backgroundColor: SoftColors.success,
    zIndex: 10000,
  },
});
