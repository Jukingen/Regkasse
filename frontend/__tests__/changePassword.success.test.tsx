import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import React from 'react';
import { Alert } from 'react-native';

import ChangePasswordScreen from '../app/(auth)/change-password';
import { changeLanguage, i18nReady } from '../i18n';

const mockReplace = jest.fn<(...args: unknown[]) => void>();
const mockLogout = jest.fn<(...args: unknown[]) => Promise<void>>();
const mockRefreshUserFromBackend = jest.fn<(...args: unknown[]) => Promise<boolean>>();
const mockChangeMyPassword = jest.fn<(...args: unknown[]) => Promise<void>>();

jest.mock('expo-router', () => ({
  router: {
    replace: (...args: unknown[]) => {
      mockReplace(...args);
    },
  },
}));

jest.mock('../contexts/AuthContext', () => ({
  useAuth: () => ({
    refreshUserFromBackend: (...args: unknown[]) => mockRefreshUserFromBackend(...args),
    logout: (...args: unknown[]) => mockLogout(...args),
  }),
}));

jest.mock('../services/api/authService', () => ({
  changeMyPassword: (...args: unknown[]) => mockChangeMyPassword(...args),
}));

jest.mock('../src/components/common/WaveLoader', () => {
  const React = require('react') as typeof import('react');
  const { Text } = require('react-native') as typeof import('react-native');
  return {
    WaveLoader: () => React.createElement(Text, null, 'loading'),
  };
});

async function renderScreen() {
  await i18nReady;
  await changeLanguage('de');
  await render(<ChangePasswordScreen />);
}

async function fillAndSubmit() {
  await act(async () => {
    await fireEvent.changeText(screen.getByPlaceholderText('Aktuelles Passwort'), 'current12');
    await fireEvent.changeText(screen.getByPlaceholderText('Neues Passwort'), 'newpass12');
    await fireEvent.changeText(
      screen.getByPlaceholderText('Neues Passwort bestätigen'),
      'newpass12'
    );
  });

  await act(async () => {
    await fireEvent.press(screen.getByText('Passwort speichern'));
  });

  await waitFor(() => {
    expect(screen.getByTestId('change-password-success')).toBeTruthy();
  });

  const buttons = (Alert.alert as unknown as jest.Mock).mock.calls[0]?.[2] as
    | { onPress?: () => void }[]
    | undefined;

  await act(async () => {
    buttons?.[0]?.onPress?.();
  });
}

describe('change password success', () => {
  beforeEach(async () => {
    mockReplace.mockReset();
    mockLogout.mockReset();
    mockRefreshUserFromBackend.mockReset();
    mockChangeMyPassword.mockReset();
    mockLogout.mockResolvedValue(undefined);
    mockChangeMyPassword.mockResolvedValue(undefined);
    jest.spyOn(Alert, 'alert').mockImplementation(() => {});
    await renderScreen();
  });

  afterEach(() => {
    jest.restoreAllMocks();
  });

  it('shows a success message and returns to login when the session must be renewed', async () => {
    mockRefreshUserFromBackend.mockResolvedValue(false);

    await fillAndSubmit();

    expect(screen.getByTestId('change-password-success').props.children).toBe(
      'Ihr Passwort wurde erfolgreich geändert.'
    );
    expect(Alert.alert).toHaveBeenCalledWith(
      'Passwort geändert',
      'Ihr Passwort wurde erfolgreich geändert.',
      expect.any(Array)
    );
    expect(mockLogout).toHaveBeenCalled();
    await waitFor(() => {
      expect(mockReplace).toHaveBeenCalledWith('/login');
    });
    expect(mockReplace).not.toHaveBeenCalledWith('/(tabs)/cash-register');
  });

  it('shows a success message and opens the cash register when the session stays valid', async () => {
    mockRefreshUserFromBackend.mockResolvedValue(true);

    await fillAndSubmit();

    expect(screen.getByText('Ihr Passwort wurde erfolgreich geändert.')).toBeTruthy();
    expect(Alert.alert).toHaveBeenCalled();
    expect(mockReplace).toHaveBeenCalledWith('/(tabs)/cash-register');
    expect(mockLogout).not.toHaveBeenCalled();
  });
});
