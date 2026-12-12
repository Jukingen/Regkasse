import { Ionicons } from '@expo/vector-icons';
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
import { View, Text, TouchableOpacity, StyleSheet } from 'react-native';


interface ErrorMessageProps {
  message: string;
  onRetry?: () => void;
  onDismiss?: () => void;
  type?: 'error' | 'warning' | 'info';
}

const ErrorMessage: React.FC<ErrorMessageProps> = ({
  message,
  onRetry,
  onDismiss,
  type = 'error',
}) => {
  const theme = useSoftTheme();
  const styles = useMemo(() => createMigratedStyles(theme), [theme]);
  const getIconName = () => {
    switch (type) {
      case 'error':
        return 'alert-circle';
      case 'warning':
        return 'warning';
      case 'info':
        return 'information-circle';
      default:
        return 'alert-circle';
    }
  };

  const getBackgroundColor = () => {
    switch (type) {
      case 'error':
        return theme.errorText;
      case 'warning':
        return theme.warningText;
      case 'info':
        return theme.infoText;
      default:
        return theme.errorText;
    }
  };

  const getTextColor = () => {
    switch (type) {
      case 'error':
        return theme.textInverse;
      case 'warning':
        return '#000';
      case 'info':
        return theme.textInverse;
      default:
        return theme.textInverse;
    }
  };

  return (
    <View style={[styles.container, { backgroundColor: getBackgroundColor() }]}>
      <View style={styles.content}>
        <Ionicons name={getIconName()} size={20} color={getTextColor()} />
        <Text style={[styles.message, { color: getTextColor() }]}>{message}</Text>
      </View>

      <View style={styles.actions}>
        {onRetry && (
          <TouchableOpacity style={styles.button} onPress={onRetry}>
            <Text style={[styles.buttonText, { color: getTextColor() }]}>Tekrar Dene</Text>
          </TouchableOpacity>
        )}

        {onDismiss && (
          <TouchableOpacity style={styles.button} onPress={onDismiss}>
            <Ionicons name="close" size={16} color={getTextColor()} />
          </TouchableOpacity>
        )}
      </View>
    </View>
  );
};

function createMigratedStyles(theme: SoftPalette) {
  return StyleSheet.create({
  container: {
    margin: SoftSpacing.sm,
    padding: SoftSpacing.sm,
    borderRadius: SoftRadius.sm,
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
  },
  content: {
    flex: 1,
    flexDirection: 'row',
    alignItems: 'center',
  },
  message: {
    ...SoftTypography.caption,
    marginLeft: SoftSpacing.xs,
    flex: 1,
  },
  actions: {
    flexDirection: 'row',
    alignItems: 'center',
  },
  button: {
    padding: SoftSpacing.xs,
    marginLeft: SoftSpacing.xs,
  },
  buttonText: {
    ...SoftTypography.caption,
    fontWeight: '600',
  },
});
}

export default ErrorMessage;
