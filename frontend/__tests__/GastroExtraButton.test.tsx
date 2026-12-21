import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { fireEvent, render, screen } from '@testing-library/react-native';
import React from 'react';

import { GastroExtraButton } from '../components/GastroExtraButton';
import { changeLanguage } from '../i18n';

const mockUseFeatureFlag = jest.fn<(name: string) => boolean>();
const mockInfo = jest.fn();

jest.mock('../hooks/useFeatureFlag', () => ({
  POS_FEATURE_FLAG_ENABLE_GASTRO_EXTRA_BUTTONS: 'EnableGastroExtraButtons',
  useFeatureFlag: (name: string) => mockUseFeatureFlag(name),
}));

jest.mock('../contexts/NotificationContext', () => ({
  useNotify: () => ({
    info: (...args: unknown[]) => mockInfo(...args),
  }),
}));

describe('GastroExtraButton', () => {
  beforeEach(async () => {
    await changeLanguage('de');
    mockUseFeatureFlag.mockReset();
    mockInfo.mockReset();
  });

  it('is hidden when EnableGastroExtraButtons is false', async () => {
    mockUseFeatureFlag.mockReturnValue(false);
    await render(<GastroExtraButton />);
    expect(screen.queryByTestId('gastro-extra-button')).toBeNull();
    expect(screen.queryByLabelText('Gastro Extra')).toBeNull();
  });

  it('is visible when EnableGastroExtraButtons is true', async () => {
    mockUseFeatureFlag.mockReturnValue(true);
    await render(<GastroExtraButton />);
    expect(screen.getByTestId('gastro-extra-button')).toBeTruthy();
    expect(screen.getByLabelText('Gastro Extra')).toBeTruthy();
    expect(mockUseFeatureFlag).toHaveBeenCalledWith('EnableGastroExtraButtons');
  });

  it('shows a Gastro Extra toast on press', async () => {
    mockUseFeatureFlag.mockReturnValue(true);
    await render(<GastroExtraButton />);
    fireEvent.press(screen.getByTestId('gastro-extra-button'));
    expect(mockInfo).toHaveBeenCalledWith('Gastro Extra', 2500);
  });
});
