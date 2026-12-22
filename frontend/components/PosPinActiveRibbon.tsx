import React from 'react';
import { StyleSheet, View } from 'react-native';

import { SoftColors } from '../constants/SoftTheme';
import { usePosPin } from '../contexts/PosPinContext';

export function PosPinActiveRibbon() {
  const { isOverrideActive } = usePosPin();
  if (!isOverrideActive) return null;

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
