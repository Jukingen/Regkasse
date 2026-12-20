import { Ionicons } from '@expo/vector-icons';
import React, { useState, useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import {
  Modal,
  View,
  Text,
  StyleSheet,
  TouchableOpacity,
  Switch,
  TextInput,
  ScrollView } from 'react-native';

import {
  SoftPosUi,
  SoftRadius,
  SoftSpacing,
  SoftTypography,
  type SoftPalette } from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { notifyMessage, useNotify } from '../contexts/NotificationContext';

interface PrinterSettingsProps {
  visible: boolean;
  onClose: () => void;
  onSave: (settings: PrinterConfig) => void;
  currentSettings: PrinterConfig;
}

interface PrinterConfig {
  enabled: boolean;
  model: string;
  paperSize: string;
  autoCut: boolean;
  printLogo: boolean;
  printTaxDetails: boolean;
  footerText: string;
}

const PrinterSettings: React.FC<PrinterSettingsProps> = ({
  visible,
  onClose,
  onSave,
  currentSettings }) => {
  const notify = useNotify();
  const { t } = useTranslation();
  const theme = useSoftTheme();
  const colorStyles = useMemo(() => createPrinterColorStyles(theme), [theme]);
  const styles = useMemo(() => composePrinterStyles(colorStyles), [colorStyles]);
  const [settings, setSettings] = useState<PrinterConfig>(currentSettings);
  const [isConnecting, setIsConnecting] = useState(false);

  const printerModels = ['EPSON TM-T88VI', 'Star TSP 700', 'Citizen CT-S310II', 'Custom Printer'];

  const paperSizes = ['80mm', '58mm', '112mm'];

  const handleConnect = async () => {
    setIsConnecting(true);
    try {
      // Simulate printer connection
      await new Promise((resolve) => setTimeout(resolve, 2000));
      notify.success(notifyMessage(t('printer.success', 'Success'), t('printer.connected', 'Printer connected successfully!')));
    } catch (error) {
      notify.error(notifyMessage(t('printer.error', 'Error'), t('printer.connectFailed', 'Failed to connect to printer. Please check the connection.')));
    } finally {
      setIsConnecting(false);
    }
  };

  const handleSave = () => {
    onSave(settings);
    onClose();
    notify.success(notifyMessage(t('printer.success', 'Success'), t('printer.saved', 'Printer settings saved successfully!')));
  };

  const handleTestPrint = () => {
    notify.error(notifyMessage(t('printer.testPrint', 'Test Print'), t('printer.testPrintMsg', 'Test receipt will be printed. Please check your printer.')));
  };

  return (
    <Modal
      visible={visible}
      animationType="slide"
      presentationStyle="pageSheet"
      onRequestClose={onClose}>
      <View style={styles.container}>
        <View style={styles.header}>
          <Text style={styles.title}>{t('printer.title', 'Printer Settings')}</Text>
          <TouchableOpacity onPress={onClose} style={styles.closeButton}>
            <Ionicons name="close" size={24} color={theme.textPrimary} />
          </TouchableOpacity>
        </View>

        <ScrollView style={styles.content} showsVerticalScrollIndicator={false}>
          {/* Connection Status */}
          <View style={styles.section}>
            <Text style={styles.sectionTitle}>
              {t('printer.connectionStatus', 'Connection Status')}
            </Text>
            <View style={styles.statusCard}>
              <View style={styles.statusInfo}>
                <Ionicons
                  name={settings.enabled ? 'checkmark-circle' : 'close-circle'}
                  size={24}
                  color={settings.enabled ? theme.successText : theme.errorText}
                />
                <Text style={styles.statusText}>
                  {settings.enabled
                    ? t('printer.connected', 'Connected')
                    : t('printer.disconnected', 'Disconnected')}
                </Text>
              </View>
              <TouchableOpacity
                style={[styles.connectButton, isConnecting && styles.connectButtonDisabled]}
                onPress={handleConnect}
                disabled={isConnecting}>
                <Text style={styles.connectButtonText}>
                  {isConnecting
                    ? t('printer.connecting', 'Connecting...')
                    : t('printer.connect', 'Connect')}
                </Text>
              </TouchableOpacity>
            </View>
          </View>

          {/* Printer Configuration */}
          <View style={styles.section}>
            <Text style={styles.sectionTitle}>{t('printer.config', 'Printer Configuration')}</Text>

            <View style={styles.settingItem}>
              <Text style={styles.settingLabel}>{t('printer.enable', 'Enable Printer')}</Text>
              <Switch
                value={settings.enabled}
                onValueChange={(value) => {
                  setSettings({ ...settings, enabled: value });
                }}
              />
            </View>

            <View style={styles.settingItem}>
              <Text style={styles.settingLabel}>{t('printer.model', 'Printer Model')}</Text>
              <View style={styles.dropdown}>
                <Text style={styles.dropdownText}>{settings.model}</Text>
                <Ionicons name="chevron-down" size={20} color={theme.textSecondary} />
              </View>
            </View>

            <View style={styles.settingItem}>
              <Text style={styles.settingLabel}>{t('printer.paperSize', 'Paper Size')}</Text>
              <View style={styles.dropdown}>
                <Text style={styles.dropdownText}>{settings.paperSize}</Text>
                <Ionicons name="chevron-down" size={20} color={theme.textSecondary} />
              </View>
            </View>

            <View style={styles.settingItem}>
              <Text style={styles.settingLabel}>{t('printer.autoCut', 'Auto Cut')}</Text>
              <Switch
                value={settings.autoCut}
                onValueChange={(value) => {
                  setSettings({ ...settings, autoCut: value });
                }}
              />
            </View>
          </View>

          {/* Receipt Settings */}
          <View style={styles.section}>
            <Text style={styles.sectionTitle}>
              {t('printer.receiptSettings', 'Receipt Settings')}
            </Text>

            <View style={styles.settingItem}>
              <Text style={styles.settingLabel}>{t('printer.printLogo', 'Print Logo')}</Text>
              <Switch
                value={settings.printLogo}
                onValueChange={(value) => {
                  setSettings({ ...settings, printLogo: value });
                }}
              />
            </View>

            <View style={styles.settingItem}>
              <Text style={styles.settingLabel}>
                {t('printer.printTaxDetails', 'Print Tax Details')}
              </Text>
              <Switch
                value={settings.printTaxDetails}
                onValueChange={(value) => {
                  setSettings({ ...settings, printTaxDetails: value });
                }}
              />
            </View>

            <View style={styles.settingItem}>
              <Text style={styles.settingLabel}>{t('printer.footerText', 'Footer Text')}</Text>
              <TextInput
                style={styles.textInput}
                value={settings.footerText}
                onChangeText={(text) => {
                  setSettings({ ...settings, footerText: text });
                }}
                placeholder={t('printer.footerTextPlaceholder', 'Enter footer text...')}
                multiline
                numberOfLines={2}
              />
            </View>
          </View>

          {/* Test Print */}
          <View style={styles.section}>
            <TouchableOpacity style={styles.testButton} onPress={handleTestPrint}>
              <Ionicons name="print-outline" size={20} color={theme.infoText} />
              <Text style={styles.testButtonText}>{t('printer.testPrint', 'Test Print')}</Text>
            </TouchableOpacity>
          </View>
        </ScrollView>

        {/* Save Button */}
        <View style={styles.footer}>
          <TouchableOpacity style={styles.saveButton} onPress={handleSave}>
            <Ionicons name="checkmark" size={20} color={theme.successText} />
            <Text style={styles.saveButtonText}>{t('printer.saveSettings', 'Save Settings')}</Text>
          </TouchableOpacity>
        </View>
      </View>
    </Modal>
  );
};

const layoutStyles = StyleSheet.create({
  container: { flex: 1 },
  header: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    padding: SoftSpacing.md,
    borderBottomWidth: 1 },
  title: { ...SoftTypography.h1 },
  closeButton: {
    minWidth: SoftPosUi.touchTargetMin,
    minHeight: SoftPosUi.touchTargetMin,
    alignItems: 'center',
    justifyContent: 'center' },
  content: { flex: 1, padding: SoftSpacing.md },
  section: { marginBottom: SoftSpacing.lg },
  sectionTitle: { ...SoftTypography.h2, marginBottom: SoftSpacing.sm },
  statusCard: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    padding: SoftSpacing.md,
    borderRadius: SoftRadius.sm },
  statusInfo: { flexDirection: 'row', alignItems: 'center' },
  statusText: { ...SoftTypography.body, marginLeft: SoftSpacing.sm },
  connectButton: {
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    borderRadius: SoftRadius.sm,
    minHeight: SoftPosUi.touchTargetMin,
    justifyContent: 'center' },
  connectButtonDisabled: { opacity: 0.5 },
  connectButtonText: { ...SoftTypography.bodySmall, fontWeight: '600' },
  settingItem: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    paddingVertical: SoftSpacing.sm,
    borderBottomWidth: 1,
    minHeight: SoftPosUi.touchTargetMin },
  settingLabel: { ...SoftTypography.body, flex: 1 },
  dropdown: {
    flexDirection: 'row',
    alignItems: 'center',
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
    minWidth: 120,
    minHeight: SoftPosUi.touchTargetMin },
  dropdownText: { ...SoftTypography.bodySmall, marginRight: SoftSpacing.xs },
  textInput: {
    borderWidth: 1,
    borderRadius: SoftRadius.sm,
    padding: SoftSpacing.sm,
    minHeight: 60,
    textAlignVertical: 'top',
    ...SoftTypography.bodySmall },
  testButton: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    padding: SoftSpacing.md,
    borderRadius: SoftRadius.sm,
    gap: SoftSpacing.sm,
    minHeight: SoftPosUi.touchTargetMin },
  testButtonText: { ...SoftTypography.h3 },
  footer: { padding: SoftSpacing.md, borderTopWidth: 1 },
  saveButton: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    padding: SoftSpacing.md,
    borderRadius: SoftRadius.sm,
    gap: SoftSpacing.sm,
    minHeight: SoftPosUi.touchTargetMin },
  saveButtonText: { ...SoftTypography.h3 } });

function createPrinterColorStyles(theme: SoftPalette) {
  return StyleSheet.create({
    container: { backgroundColor: theme.bgPrimary },
    header: { borderBottomColor: theme.border },
    title: { color: theme.textPrimary },
    sectionTitle: { color: theme.textPrimary },
    statusCard: { backgroundColor: theme.bgCard },
    statusText: { color: theme.textPrimary },
    connectButton: { backgroundColor: theme.accentDark },
    connectButtonText: { color: theme.textInverse },
    settingItem: { borderBottomColor: theme.border },
    settingLabel: { color: theme.textPrimary },
    dropdown: { backgroundColor: theme.bgSecondary },
    dropdownText: { color: theme.textPrimary },
    textInput: {
      borderColor: theme.border,
      color: theme.textPrimary,
      backgroundColor: theme.bgCard },
    testButton: { backgroundColor: theme.infoBg },
    testButtonText: { color: theme.infoText },
    footer: { borderTopColor: theme.border },
    saveButton: { backgroundColor: theme.successBg },
    saveButtonText: { color: theme.successText } });
}

type PrinterColorStyles = ReturnType<typeof createPrinterColorStyles>;

function composePrinterStyles(colorStyles: PrinterColorStyles) {
  return {
    container: [layoutStyles.container, colorStyles.container],
    header: [layoutStyles.header, colorStyles.header],
    title: [layoutStyles.title, colorStyles.title],
    closeButton: layoutStyles.closeButton,
    content: layoutStyles.content,
    section: layoutStyles.section,
    sectionTitle: [layoutStyles.sectionTitle, colorStyles.sectionTitle],
    statusCard: [layoutStyles.statusCard, colorStyles.statusCard],
    statusInfo: layoutStyles.statusInfo,
    statusText: [layoutStyles.statusText, colorStyles.statusText],
    connectButton: [layoutStyles.connectButton, colorStyles.connectButton],
    connectButtonDisabled: layoutStyles.connectButtonDisabled,
    connectButtonText: [layoutStyles.connectButtonText, colorStyles.connectButtonText],
    settingItem: [layoutStyles.settingItem, colorStyles.settingItem],
    settingLabel: [layoutStyles.settingLabel, colorStyles.settingLabel],
    dropdown: [layoutStyles.dropdown, colorStyles.dropdown],
    dropdownText: [layoutStyles.dropdownText, colorStyles.dropdownText],
    textInput: [layoutStyles.textInput, colorStyles.textInput],
    testButton: [layoutStyles.testButton, colorStyles.testButton],
    testButtonText: [layoutStyles.testButtonText, colorStyles.testButtonText],
    footer: [layoutStyles.footer, colorStyles.footer],
    saveButton: [layoutStyles.saveButton, colorStyles.saveButton],
    saveButtonText: [layoutStyles.saveButtonText, colorStyles.saveButtonText] };
}

export default PrinterSettings;
