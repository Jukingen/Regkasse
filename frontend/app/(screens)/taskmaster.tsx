/**
 * TaskMaster Tab Screen - AI destekli görev yönetimi ekranı
 *
 * Bu ekran, task-master-ai entegrasyonu ile gelişmiş görev yönetimi sunar.
 * RKSV kurallarına uygun olarak tasarlanmış, Almanca UI ile çok dilli destek içerir.
 *
 * Özellikler:
 * - Task-Master-AI dashboard entegrasyonu
 * - Responsive mobil tasarım
 * - Offline çalışma desteği
 * - RKSV compliance tracking
 * - AI destekli görev analizi
 *
 * @author Frontend Team
 * @version 1.0.0
 * @since 2025-01-10
 */

import { Ionicons } from '@expo/vector-icons';
import { Stack } from 'expo-router';
import React, { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { View, Text, StyleSheet, TouchableOpacity, Alert } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import TaskMasterDashboard from '../../components/TaskMasterDashboard';
import { type SoftPalette } from '../../constants/SoftTheme';
import { useAuth } from '../../contexts/AuthContext';
import { useSoftTheme } from '../../hooks/useSoftTheme';

export default function TaskMasterScreen() {
  const { t } = useTranslation();
  const { user } = useAuth();
  const theme = useSoftTheme();
  const styles = useMemo(() => createTaskMasterStyles(theme), [theme]);
  const [showDashboard, setShowDashboard] = useState(false);

  /**
   * TaskMaster dashboard'unu aç
   */
  const handleOpenDashboard = () => {
    // Kullanıcı yetki kontrolü
    if (!user) {
      Alert.alert(
        t('error', 'Fehler'),
        t('taskmaster.notAuthenticated', 'Sie sind nicht angemeldet'),
        [{ text: t('ok', 'OK') }]
      );
      return;
    }

    setShowDashboard(true);
  };

  /**
   * Dashboard'u kapat
   */
  const handleCloseDashboard = () => {
    setShowDashboard(false);
  };

  /**
   * Hızlı görev oluşturma örnekleri
   */
  const quickTaskExamples: {
    title: string;
    description: string;
    icon: keyof typeof Ionicons.glyphMap;
    color: string;
  }[] = [
    {
      title: t('taskmaster.quick_rksv', 'RKSV Compliance Prüfung'),
      description: t('taskmaster.quick_rksv_desc', 'TSE Signatur und Compliance überprüfen'),
      icon: 'shield-checkmark-outline',
      color: theme.errorText,
    },
    {
      title: t('taskmaster.quick_tse', 'TSE Integration'),
      description: t('taskmaster.quick_tse_desc', 'TSE Gerät Verbindung testen'),
      icon: 'hardware-chip-outline',
      color: theme.warningText,
    },
    {
      title: t('taskmaster.quick_invoice', 'Rechnungsmanagement'),
      description: t('taskmaster.quick_invoice_desc', 'Rechnungen verwalten und prüfen'),
      icon: 'document-outline',
      color: theme.infoText,
    },
    {
      title: t('taskmaster.quick_payment', 'Zahlungsabwicklung'),
      description: t('taskmaster.quick_payment_desc', 'Payment Gateway testen'),
      icon: 'card-outline',
      color: theme.successText,
    },
  ];

  return (
    <SafeAreaView style={styles.container} edges={['top', 'bottom']}>
      <Stack.Screen
        options={{
          title: t('taskmaster.title', 'Task Master AI'),
          headerStyle: { backgroundColor: theme.bgPrimary },
          headerTitleStyle: { fontWeight: 'bold', color: theme.textPrimary },
        }}
      />

      <View style={styles.content}>
        {/* Header Section */}
        <View style={styles.header}>
          <View style={styles.headerIcon}>
            <Ionicons name="analytics" size={32} color={theme.infoText} />
          </View>
          <Text style={styles.headerTitle}>
            {t('taskmaster.welcome_title', 'AI-powered Task Management')}
          </Text>
          <Text style={styles.headerSubtitle}>
            {t(
              'taskmaster.welcome_subtitle',
              'Optimieren Sie Ihren Arbeitsablauf mit künstlicher Intelligenz'
            )}
          </Text>
        </View>

        {/* Main Dashboard Button */}
        <TouchableOpacity style={styles.mainButton} onPress={handleOpenDashboard}>
          <View style={styles.mainButtonContent}>
            <Ionicons name="grid-outline" size={24} color={theme.textInverse} />
            <Text style={styles.mainButtonText}>
              {t('taskmaster.open_dashboard', 'Task Dashboard öffnen')}
            </Text>
          </View>
          <Ionicons name="chevron-forward" size={20} color={theme.textInverse} />
        </TouchableOpacity>

        {/* Features Overview */}
        <View style={styles.featuresSection}>
          <Text style={styles.sectionTitle}>
            {t('taskmaster.features_title', 'Hauptfunktionen')}
          </Text>

          <View style={styles.featureGrid}>
            {quickTaskExamples.map((feature, index) => (
              <TouchableOpacity
                key={index}
                style={[styles.featureCard, { borderLeftColor: feature.color }]}
                onPress={handleOpenDashboard}>
                <View style={styles.featureIconContainer}>
                  <Ionicons name={feature.icon} size={24} color={feature.color} />
                </View>
                <View style={styles.featureContent}>
                  <Text style={styles.featureTitle}>{feature.title}</Text>
                  <Text style={styles.featureDescription}>{feature.description}</Text>
                </View>
                <Ionicons name="chevron-forward" size={16} color={theme.textMuted} />
              </TouchableOpacity>
            ))}
          </View>
        </View>

        {/* Info Section */}
        <View style={styles.infoSection}>
          <View style={styles.infoCard}>
            <Ionicons name="information-circle-outline" size={20} color={theme.infoText} />
            <Text style={styles.infoText}>
              {t(
                'taskmaster.info_text',
                'Task Master AI hilft Ihnen bei der effizienten Verwaltung Ihrer Aufgaben mit KI-Unterstützung und RKSV-Compliance.'
              )}
            </Text>
          </View>
        </View>

        {/* User Info */}
        {user && (
          <View style={styles.userInfo}>
            <Text style={styles.userInfoText}>
              {t('taskmaster.logged_in_as', 'Angemeldet als')}: {user.email}
            </Text>
            <Text style={styles.userRoleText}>
              {t('taskmaster.role', 'Rolle')}: {user.role}
            </Text>
          </View>
        )}
      </View>

      {/* TaskMaster Dashboard Modal */}
      <TaskMasterDashboard visible={showDashboard} onClose={handleCloseDashboard} />
    </SafeAreaView>
  );
}

function createTaskMasterStyles(theme: SoftPalette) {
  return StyleSheet.create({
    container: {
      flex: 1,
      backgroundColor: theme.bgPrimary,
    },
    content: {
      flex: 1,
      padding: 20,
    },
    header: {
      alignItems: 'center',
      marginBottom: 30,
      paddingVertical: 20,
    },
    headerIcon: {
      width: 80,
      height: 80,
      borderRadius: 40,
      backgroundColor: theme.bgCard,
      justifyContent: 'center',
      alignItems: 'center',
      marginBottom: 15,
      shadowColor: theme.textPrimary,
      shadowOffset: { width: 0, height: 2 },
      shadowOpacity: 0.1,
      shadowRadius: 8,
      elevation: 4,
    },
    headerTitle: {
      fontSize: 24,
      fontWeight: 'bold',
      color: theme.textPrimary,
      textAlign: 'center',
      marginBottom: 8,
    },
    headerSubtitle: {
      fontSize: 16,
      color: theme.textSecondary,
      textAlign: 'center',
      lineHeight: 22,
    },
    mainButton: {
      backgroundColor: theme.accentDark,
      paddingVertical: 18,
      paddingHorizontal: 20,
      borderRadius: 12,
      flexDirection: 'row',
      alignItems: 'center',
      justifyContent: 'space-between',
      marginBottom: 30,
      shadowColor: theme.accentDark,
      shadowOffset: { width: 0, height: 4 },
      shadowOpacity: 0.3,
      shadowRadius: 8,
      elevation: 6,
    },
    mainButtonContent: {
      flexDirection: 'row',
      alignItems: 'center',
    },
    mainButtonText: {
      color: theme.textInverse,
      fontSize: 18,
      fontWeight: 'bold',
      marginLeft: 12,
    },
    featuresSection: {
      marginBottom: 30,
    },
    sectionTitle: {
      fontSize: 20,
      fontWeight: 'bold',
      color: theme.textPrimary,
      marginBottom: 15,
    },
    featureGrid: {
      gap: 12,
    },
    featureCard: {
      backgroundColor: theme.bgCard,
      padding: 16,
      borderRadius: 12,
      flexDirection: 'row',
      alignItems: 'center',
      borderLeftWidth: 4,
      shadowColor: theme.textPrimary,
      shadowOffset: { width: 0, height: 2 },
      shadowOpacity: 0.1,
      shadowRadius: 4,
      elevation: 3,
    },
    featureIconContainer: {
      width: 40,
      height: 40,
      borderRadius: 20,
      backgroundColor: theme.bgSecondary,
      justifyContent: 'center',
      alignItems: 'center',
      marginRight: 12,
    },
    featureContent: {
      flex: 1,
    },
    featureTitle: {
      fontSize: 16,
      fontWeight: '600',
      color: theme.textPrimary,
      marginBottom: 4,
    },
    featureDescription: {
      fontSize: 14,
      color: theme.textSecondary,
      lineHeight: 18,
    },
    infoSection: {
      marginBottom: 20,
    },
    infoCard: {
      backgroundColor: theme.infoBg,
      padding: 16,
      borderRadius: 12,
      flexDirection: 'row',
      alignItems: 'flex-start',
    },
    infoText: {
      flex: 1,
      fontSize: 14,
      color: theme.infoText,
      lineHeight: 20,
      marginLeft: 12,
    },
    userInfo: {
      backgroundColor: theme.bgCard,
      padding: 16,
      borderRadius: 12,
      borderWidth: 1,
      borderColor: theme.border,
    },
    userInfoText: {
      fontSize: 14,
      color: theme.textPrimary,
      marginBottom: 4,
    },
    userRoleText: {
      fontSize: 12,
      color: theme.textSecondary,
      textTransform: 'capitalize',
    },
  });
}
