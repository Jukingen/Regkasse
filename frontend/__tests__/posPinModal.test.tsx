import { describe, expect, it, jest } from '@jest/globals';
import { fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import React from 'react';

import { PosPinModal } from '../components/PosPinModal';
import { changeLanguage } from '../i18n';

describe('PosPinModal', () => {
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
    await fireEvent.changeText(screen.getByTestId('pos-pin-input'), '1034');
    await fireEvent.press(screen.getByTestId('pos-pin-confirm'));
    await waitFor(() => {
      expect(onSubmit.mock.calls[0]?.[0]).toBe('1034');
    });
  });

  it('shows Falsche PIN when verify fails', async () => {
    await changeLanguage('de');
    const onSubmit = jest.fn<(pin: string) => Promise<void>>(() => {
      const err = Object.assign(new Error('invalid pin'), { response: { status: 401 } });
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

    await fireEvent.changeText(await screen.findByTestId('pos-pin-input'), '0000');
    await fireEvent.press(screen.getByTestId('pos-pin-confirm'));
    await waitFor(() => {
      expect(screen.getByTestId('pos-pin-error')).toHaveTextContent('Falsche PIN');
    });
  });
});
