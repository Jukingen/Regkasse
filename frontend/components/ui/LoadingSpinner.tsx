import React, { useMemo } from 'react';
import {
  SoftPosUi,
  SoftRadius,
  SoftShadows,
  SoftSpacing,
  SoftTypography,
  type SoftPalette,
} from '../../constants/SoftTheme';
import { useSoftTheme } from '../../hooks/useSoftTheme';
import { View, Text, StyleSheet } from 'react-native';

import { WaveLoader } from '../../src/components/common/WaveLoader';

interface LoadingSpinnerProps {
  message?: string;
  size?: 'small' | 'large';
  color?: string;
}

const WAVE_SIZE: Record<'small' | 'large', number> = {
  small: 22,
  large: 32,
};

const LoadingSpinner: React.FC<LoadingSpinnerProps> = ({
  message = 'Wird geladen…',
  size = 'large',
  color,
}) => {
  const theme = useSoftTheme();
  const styles = useMemo(() => createMigratedStyles(theme), [theme]);
  const barColor = color ?? theme.accentDark;
  return (
    <View style={styles.container}>
      <WaveLoader size={WAVE_SIZE[size]} color={barColor} />
      {message ? <Text style={styles.message}>{message}</Text> : null}
    </View>
  );
};

function createMigratedStyles(theme: SoftPalette) {
  return StyleSheet.create({
  container: {
    flex: 1,
    justifyContent: 'center',
    alignItems: 'center',
    padding: SoftSpacing.lg,
  },
  message: {
    ...SoftTypography.body,
    color: theme.textSecondary,
    marginTop: SoftSpacing.sm,
    textAlign: 'center',
  },
});
}

export default LoadingSpinner;
