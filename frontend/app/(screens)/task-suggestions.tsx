/**
 * Task Suggestions Screen - Görev önerileri demo ekranı
 *
 * Bu ekran, Task-Master AI sisteminden nasıl görev önerileri alacağınızı
 * gösterir ve test etmenize olanak sağlar.
 *
 * @author Frontend Team
 * @version 1.0.0
 * @since 2025-01-10
 */

import { Stack } from 'expo-router';
import React from 'react';
import { useTranslation } from 'react-i18next';

import TaskSuggestionsDemo from '../../components/TaskSuggestionsDemo';
import { useSoftTheme } from '../../hooks/useSoftTheme';

export default function TaskSuggestionsScreen() {
  const { t } = useTranslation();
  const theme = useSoftTheme();

  return (
    <>
      <Stack.Screen
        options={{
          title: 'Task Suggestions Demo',
          headerStyle: { backgroundColor: theme.bgPrimary },
          headerTitleStyle: { fontWeight: 'bold', color: theme.textPrimary },
        }}
      />

      <TaskSuggestionsDemo />
    </>
  );
}
