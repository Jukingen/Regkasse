import { describe, expect, it, jest, beforeEach, afterEach } from '@jest/globals';
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import React from 'react';

import { PosPinModal } from '../components/PosPinModal';
import { changeLanguage } from '../i18n';
import { fetchPosPinStatus } from '../services/api/posPinService';

jest.mock('../services/api/posPinService', () => ({
  fetchPosPinStatus: jest.fn(),
}));

const fetchStatus = fetchPosPinStatus as jest.MockedFunction<typeof fetchPosPinStatus>;

describe('PosPinModal', () => {
  beforeEach(() => {
    fetchStatus.mockReset();
    fetchStatus.mockResolvedValue({
      isLocked: false,
      remainingAttempts: 5,
      lockoutRemainingSeconds: 0,
      lockoutDurationSeconds: 300,
    });
  });

  afterEach(() => {
    jest.useRealTimers();
  });

  it('opens with the action description and confirms a 4-digit PIN', async () => {
    await changeLanguage('de');
    const onSubmit = jest.fn<(pin: string) => Promise<void>>(() => Promise.resolve());
    await render(
      <PosPinModal
        visible
        description="Nullbeleg erstellen"
        onCancel={() => undefined}
        onSubmit={onSubmit}
      />
    );

    expect(screen.getByText('PIN eingeben')).toBeTruthy();
    expect(screen.getByText('Nullbeleg erstellen')).toBeTruthy();
    await waitFor(() => {
      expect(screen.getByTestId('pos-pin-attempts')).toHaveTextContent('Noch 5 Versuche');
    });
    await fireEvent.changeText(screen.getByTestId('pos-pin-input'), '1034');
    await fireEvent.press(screen.getByTestId('pos-pin-confirm'));
    await waitFor(() => {
      expect(onSubmit.mock.calls[0]?.[0]).toBe('1034');
    });
  });

  it('shows remaining attempts and updates them after a wrong PIN', async () => {
    await changeLanguage('de');
    const onSubmit = jest.fn<(pin: string) => Promise<void>>(() => {
      const err = Object.assign(new Error('invalid pin'), {
        status: 401,
        data: {
          errorCode: 'POS_PIN_WRONG',
          remainingAttempts: 4,
          isLocked: false,
          lockoutRemainingSeconds: 0,
        },
      });
      return Promise.reject(err);
    });
    await render(
      <PosPinModal
        visible
        description="Storno durchführen"
        onCancel={() => undefined}
        onSubmit={onSubmit}
      />
    );

    await waitFor(() => {
      expect(screen.getByTestId('pos-pin-attempts')).toHaveTextContent('Noch 5 Versuche');
    });
    await fireEvent.changeText(await screen.findByTestId('pos-pin-input'), '0000');
    await fireEvent.press(screen.getByTestId('pos-pin-confirm'));
    await waitFor(() => {
      expect(screen.getByTestId('pos-pin-error')).toHaveTextContent('Falsche PIN');
    });
    expect(screen.getByTestId('pos-pin-attempts')).toHaveTextContent('Noch 4 Versuche');
  });

  it('shows lockout countdown and re-enables input when it ends', async () => {
    await changeLanguage('de');
    jest.useFakeTimers();
    fetchStatus
      .mockResolvedValueOnce({
        isLocked: true,
        remainingAttempts: 0,
        lockoutRemainingSeconds: 2,
        lockoutDurationSeconds: 300,
      })
      .mockResolvedValue({
        isLocked: false,
        remainingAttempts: 5,
        lockoutRemainingSeconds: 0,
        lockoutDurationSeconds: 300,
      });

    await render(
      <PosPinModal
        visible
        description="Kassenlade öffnen"
        onCancel={() => undefined}
        onSubmit={jest.fn<(pin: string) => Promise<void>>(() => Promise.resolve())}
      />
    );

    await waitFor(() => {
      expect(screen.getByTestId('pos-pin-lockout')).toHaveTextContent('Gesperrt für 00:02');
    });
    expect(screen.getByTestId('pos-pin-input').props.editable).toBe(false);

    await act(async () => {
      jest.advanceTimersByTime(1000);
    });
    expect(screen.getByTestId('pos-pin-lockout')).toHaveTextContent('Gesperrt für 00:01');

    await act(async () => {
      jest.advanceTimersByTime(1000);
    });
    await waitFor(() => {
      expect(screen.getByTestId('pos-pin-attempts')).toHaveTextContent('Noch 5 Versuche');
    });
    expect(screen.getByTestId('pos-pin-input').props.editable).toBe(true);
  });
});
