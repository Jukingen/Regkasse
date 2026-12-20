import React, { createContext, useContext, useState, useEffect } from 'react';
import { useColorScheme } from 'react-native';

import { SoftColorsDark, SoftColorsLight } from '../constants/SoftTheme';
import { storage } from '../utils/storage';

type ThemeMode = 'light' | 'dark' | 'system';

function readStoredThemeMode(): ThemeMode {
  if (typeof window === 'undefined' || !window.localStorage) {
    return 'system';
  }
  try {
    const saved = window.localStorage.getItem('themeMode');
    if (saved === 'light' || saved === 'dark' || saved === 'system') {
      return saved;
    }
  } catch {
    return 'system';
  }
  return 'system';
}

interface ThemeContextType {
  /** Chrome colors for existing readers. Values come from SoftColorsLight / SoftColorsDark. */
  theme: {
    background: string;
    text: string;
    primary: string;
    success: string;
    error: string;
    warning: string;
    info: string;
  };
  themeMode: ThemeMode;
  setThemeMode: (mode: ThemeMode) => void;
  isDark: boolean;
}

const ThemeContext = createContext<ThemeContextType | undefined>(undefined);

export const ThemeProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const systemColorScheme = useColorScheme();
  const [themeMode, setThemeMode] = useState<ThemeMode>(() => readStoredThemeMode());

  useEffect(() => {
    // Kaydedilmiş tema tercihini yükle
    const loadThemePreference = async () => {
      try {
        const savedThemeMode = await storage.getItem('themeMode');
        if (savedThemeMode) {
          setThemeMode(savedThemeMode as ThemeMode);
        }
      } catch (error) {
        console.error('Tema tercihi yüklenirken hata:', error);
      }
    };

    loadThemePreference();
  }, []);

  const handleThemeModeChange = async (mode: ThemeMode) => {
    try {
      await storage.setItem('themeMode', mode);
      setThemeMode(mode);
    } catch (error) {
      console.error('Tema tercihi kaydedilirken hata:', error);
    }
  };

  const isDark = themeMode === 'system' ? systemColorScheme === 'dark' : themeMode === 'dark';
  const palette = isDark ? SoftColorsDark : SoftColorsLight;
  const theme = {
    background: palette.bgPrimary,
    text: palette.textPrimary,
    primary: palette.accentDark,
    success: palette.success,
    error: palette.error,
    warning: palette.warning,
    info: palette.info,
  };

  return (
    <ThemeContext.Provider
      value={{
        theme,
        themeMode,
        setThemeMode: handleThemeModeChange,
        isDark,
      }}>
      {children}
    </ThemeContext.Provider>
  );
};

export const useTheme = () => {
  const context = useContext(ThemeContext);
  if (context === undefined) {
    throw new Error('useTheme must be used within a ThemeProvider');
  }
  return context;
};
