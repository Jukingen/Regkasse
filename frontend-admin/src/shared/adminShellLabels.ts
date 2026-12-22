/** Stable href for the admin overview (dashboard) breadcrumb. */
export const ADMIN_OVERVIEW_HREF = '/dashboard' as const;

/** i18n key for overview breadcrumb title (`common.breadcrumb.overview`). */
export const ADMIN_OVERVIEW_BREADCRUMB_KEY = 'common.breadcrumb.overview' as const;

export type AdminBreadcrumbItem = { title: string; href?: string };

/** Build overview breadcrumb with active locale (preferred over hardcoded German). */
export function adminOverviewCrumb(t: (key: string) => string): AdminBreadcrumbItem {
  return { title: t(ADMIN_OVERVIEW_BREADCRUMB_KEY), href: ADMIN_OVERVIEW_HREF };
}

/**
 * Build a page breadcrumb trail that always starts with Übersicht (unless disabled).
 * Use with {@link AdminPageHeader} `breadcrumbs` prop.
 */
export function buildAdminBreadcrumbs(
  t: (key: string) => string,
  items: AdminBreadcrumbItem[],
  options?: { includeOverview?: boolean }
): AdminBreadcrumbItem[] {
  const includeOverview = options?.includeOverview !== false;
  return includeOverview ? [adminOverviewCrumb(t), ...items] : [...items];
}

/** Backward-compatible default (de) overview breadcrumb for pages not yet wired to `t`. */
export const ADMIN_OVERVIEW_CRUMB = { title: 'Übersicht', href: ADMIN_OVERVIEW_HREF } as const;

/** Sidebar section key map (non-route keys); keep in sync with grouped layout menu. */
export const ADMIN_NAV_GROUP_LABEL_KEYS = {
  operations: 'adminShell.group.operations',
  salesTransactions: 'adminShell.group.salesTransactions',
  catalogPricing: 'adminShell.group.catalogPricing',
  customersBenefits: 'adminShell.group.customersBenefits',
  reportingAnalytics: 'adminShell.group.reportingAnalytics',
  fiscalCompliance: 'adminShell.group.fiscalCompliance',
  verwaltung: 'adminShell.group.verwaltung',
  administration: 'nav.administration',
  securityTse: 'nav.securityTse',
  deploymentSystem: 'nav.deploymentSystem',
  monitoringLogs: 'nav.monitoringLogs',
  rksv: 'adminShell.group.rksv',
} as const;

/** Backward-compatible default (de) sidebar section labels. */
export const ADMIN_NAV_GROUP_LABELS = {
  operations: 'Betrieb',
  salesTransactions: 'Verkauf & Vorgänge',
  catalogPricing: 'Sortiment & Preise',
  customersBenefits: 'Kunden & Vorteile',
  reportingAnalytics: 'Berichte & Auswertungen',
  fiscalCompliance: 'Fiskal, Compliance & Audit',
  verwaltung: 'Verwaltung',
  rksv: 'RKSV',
} as const;

/** Main sidebar link translation key map. */
export const ADMIN_NAV_LABEL_KEYS = {
  overview: 'nav.overview',
  invoices: 'nav.invoices',
  products: 'nav.products',
  pricingRules: 'nav.pricingRules',
  modifierGroups: 'nav.modifierGroups',
  categories: 'nav.categories',
  inventory: 'nav.inventory',
  suppliers: 'nav.suppliers',
  customers: 'nav.customers',
  benefitDefinitions: 'nav.benefitDefinitions',
  benefitAssignments: 'nav.benefitAssignments',
  receipts: 'nav.receipts',
  receiptTemplates: 'nav.receiptTemplates',
  receiptGenerate: 'nav.receiptGenerate',
  tables: 'nav.tables',
  auditLogs: 'nav.auditLogs',
  fiscalExportAuditLogs: 'nav.fiscalExportAuditLogs',
  payments: 'nav.payments',
  stornoRefundAudit: 'nav.stornoRefundAudit',
  vouchers: 'nav.vouchers',
  tagesabschluss: 'nav.tagesabschluss',
  operationsCenter: 'nav.operationsCenter',
  reporting: 'nav.reporting',
  reportCenter: 'nav.reportCenter',
  staffPerformance: 'nav.staffPerformance',
  dailyClosingSummary: 'nav.dailyClosingSummary',
  tagesbericht: 'nav.tagesbericht',
  steuerberichte: 'nav.steuerberichte',
  salesDetailed: 'nav.salesDetailed',
  monatsbericht: 'nav.monatsbericht',
  jahresbericht: 'nav.jahresbericht',
  users: 'nav.users',
  accessHub: 'nav.accessHub',
  accessOverview: 'nav.accessOverview',
  accessRoles: 'nav.accessRoles',
  accessMatrix: 'nav.accessMatrix',
  /** Sidebar: Einstellungen-Gruppe (Parent) */
  settingsHub: 'nav.settingsHub',
  /** Firma, FinanzOnline, TSE – Route /settings */
  companySettings: 'nav.companySettings',
  receiptSettings: 'nav.receiptSettings',
  workingHours: 'nav.workingHours',
  posLayout: 'nav.posLayout',
  posPin: 'nav.posPin',
  kitchen: 'nav.kitchen',
  extensions: 'nav.extensions',
  taxGroups: 'nav.taxGroups',
  taxHistory: 'nav.taxHistory',
  sessionSettings: 'nav.sessionSettings',
  activeSessions: 'nav.activeSessions',
  offlineSettings: 'nav.offlineSettings',
  personalization: 'nav.personalization',
  settings: 'nav.settings.title',
  paymentMethods: 'nav.paymentMethods',
  paymentGateway: 'nav.paymentGateway',
  backupDr: 'nav.backupDr',
  developmentMode: 'nav.developmentMode',
  rksvRuntimeConfig: 'nav.rksvRuntimeConfig',
  timeSync: 'nav.timeSync',
  myProfile: 'nav.myProfile',
  changeUsername: 'nav.changeUsername',
  changePassword: 'nav.changePassword',
  logout: 'nav.logout',
  rksvOperationsOverview: 'nav.rksvOperationsOverview',
  finanzOnlineAbgleich: 'nav.finanzOnlineAbgleich',
  /** Payment-row FinanzOnline list (legacy); prefer Outbox for SOAP pipeline. */
  finanzOnlineAbgleichLegacy: 'nav.finanzOnlineAbgleichLegacy',
  finanzOnlineOutbox: 'nav.finanzOnlineOutbox',
  /** Dashboard under Reporting & Analytics (distinct from RKSV overview). */
  reportingDashboard: 'nav.reportingDashboard',
  /** Super Admin: cash registers scoped by tenant. */
  superAdminCashRegisters: 'nav.superAdminCashRegisters',
  /** Nested formal DEP reports under Reporting. */
  reportingFormalReports: 'nav.reportingFormalReports',
} as const;

/** Backward-compatible default (de) navigation labels. */
export const ADMIN_NAV_LABELS = {
  overview: 'Übersicht',
  invoices: 'Rechnungen',
  products: 'Produkte',
  pricingRules: 'Preisregeln',
  modifierGroups: 'Add-on-Gruppen',
  categories: 'Kategorien',
  inventory: 'Lager',
  suppliers: 'Lieferanten',
  customers: 'Kunden',
  benefitDefinitions: 'Vorteile (Definitionen)',
  benefitAssignments: 'Vorteile (Zuweisungen)',
  receipts: 'Belege',
  receiptTemplates: 'Belegvorlagen',
  receiptGenerate: 'Belegvorschau',
  tables: 'Tische',
  auditLogs: 'Audit-Protokoll',
  fiscalExportAuditLogs: 'Fiscal-Export Audit',
  payments: 'Zahlungen',
  stornoRefundAudit: 'Storno & Rückerstattung (Audit)',
  vouchers: 'Gutscheine',
  tagesabschluss: 'Operativer Tagesabschluss',
  operationsCenter: 'Operations Center',
  reporting: 'Operative Berichte',
  reportCenter: 'Report Center',
  staffPerformance: 'Personal / Kassenleistung',
  dailyClosingSummary: 'Tagesabschluss (Übersicht)',
  tagesbericht: 'Tagesbericht (formal)',
  steuerberichte: 'Steuerberichte',
  salesDetailed: 'Detaillierter Umsatz',
  monatsbericht: 'Monatsbericht (formal)',
  jahresbericht: 'Jahresbericht (formal)',
  users: 'Benutzer',
  settingsHub: 'Einstellungen',
  companySettings: 'Firma & Fiskal',
  receiptSettings: 'Belegtext',
  workingHours: 'Öffnungszeiten',
  posLayout: 'Kassenlayout',
  posPin: 'POS-PIN',
  taxGroups: 'Steuergruppen',
  taxHistory: 'Steueränderungsverlauf',
  settings: 'Einstellungen',
  paymentMethods: 'Zahlungsarten',
  paymentGateway: 'Zahlungs-Gateway',
  backupDr: 'Backup & DR',
  developmentMode: 'Entwicklungsmodus',
  myProfile: 'Mein Profil',
  logout: 'Abmelden',
  rksvOperationsOverview: 'RKSV Übersicht',
  finanzOnlineAbgleich: 'FinanzOnline-Abgleich',
  finanzOnlineAbgleichLegacy: 'FinanzOnline-Abgleich (Legacy)',
  /** Outbox / SOAP pipeline operational list (non-payment-centric). */
  finanzOnlineOutbox: 'FinanzOnline · Outbox',
  reportingDashboard: 'Dashboard',
  reportingFormalReports: 'Formale Berichte',
} as const;
