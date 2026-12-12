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
import { View, Text, StyleSheet } from 'react-native';

interface ErrorMessageProps {
  message: string;
  type?: 'error' | 'warning' | 'info';
  showIcon?: boolean;
}

export const ErrorMessage: React.FC<ErrorMessageProps> = ({
  message,
  type = 'error',
  showIcon = true,
}) => {
  const theme = useSoftTheme();
  const styles = useMemo(() => createMigratedStyles(theme), [theme]);
  const getTypeStyles = () => {
    switch (type) {
      case 'warning':
        return {
          backgroundColor: theme.warningBg,
          borderColor: theme.warningText,
          textColor: theme.warningText,
          iconColor: theme.warningText,
          iconName: 'warning-outline' as const,
        };
      case 'info':
        return {
          backgroundColor: theme.infoBg,
          borderColor: theme.infoText,
          textColor: theme.infoText,
          iconColor: theme.infoText,
          iconName: 'information-circle-outline' as const,
        };
      default: // error
        return {
          backgroundColor: theme.errorBg,
          borderColor: theme.errorText,
          textColor: theme.errorText,
          iconColor: theme.errorText,
          iconName: 'alert-circle-outline' as const,
        };
    }
  };

  const typeStyles = getTypeStyles();

  return (
    <View
      style={[
        styles.container,
        { backgroundColor: typeStyles.backgroundColor, borderColor: typeStyles.borderColor },
      ]}>
      {showIcon && (
        <Ionicons
          name={typeStyles.iconName}
          size={16}
          color={typeStyles.iconColor}
          style={styles.icon}
        />
      )}
      <Text style={[styles.text, { color: typeStyles.textColor }]}>{message}</Text>
    </View>
  );
};

function createMigratedStyles(theme: SoftPalette) {
  return StyleSheet.create({
  container: {
    flexDirection: 'row',
    alignItems: 'center',
    paddingVertical: 12,
    paddingHorizontal: 16,
    borderRadius: 8,
    borderWidth: 1,
    marginBottom: 16,
  },
  icon: {
    marginRight: 8,
  },
  text: {
    fontSize: 14,
    fontWeight: '500',
    flex: 1,
  },
});
}
