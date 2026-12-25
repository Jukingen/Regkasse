/** Canonical roles – aligned with backend Roles.cs. SuperAdmin is sole top admin. */
export enum UserRole {
  SuperAdmin = 'SuperAdmin',
  Manager = 'Manager',
  Cashier = 'Cashier',
  Waiter = 'Waiter',
  Kitchen = 'Kitchen',
  ReportViewer = 'ReportViewer',
  Accountant = 'Accountant',
}

export interface Permission {
  resource: string;
  action: string;
  roles: UserRole[];
}

export const PERMISSIONS: Permission[] = [
  // POS – Cashier, Manager, SuperAdmin
  {
    resource: 'sales',
    action: 'create',
    roles: [UserRole.Cashier, UserRole.Waiter, UserRole.Manager, UserRole.SuperAdmin],
  },
  {
    resource: 'sales',
    action: 'view',
    roles: [UserRole.Cashier, UserRole.Waiter, UserRole.Manager, UserRole.SuperAdmin],
  },
  {
    resource: 'products',
    action: 'view',
    roles: [UserRole.Cashier, UserRole.Waiter, UserRole.Manager, UserRole.SuperAdmin],
  },
  {
    resource: 'cart',
    action: 'manage',
    roles: [UserRole.Cashier, UserRole.Manager, UserRole.SuperAdmin],
  },
  {
    resource: 'cart',
    action: 'view',
    roles: [UserRole.Waiter, UserRole.Cashier, UserRole.Manager, UserRole.SuperAdmin],
  },
  {
    resource: 'payment',
    action: 'process',
    roles: [UserRole.Cashier, UserRole.Waiter, UserRole.Manager, UserRole.SuperAdmin],
  },
  {
    resource: 'invoice',
    action: 'create',
    roles: [UserRole.Cashier, UserRole.Manager, UserRole.SuperAdmin],
  },
  {
    resource: 'customers',
    action: 'view',
    roles: [UserRole.Cashier, UserRole.Waiter, UserRole.Manager, UserRole.SuperAdmin],
  },
  {
    resource: 'barcode',
    action: 'scan',
    roles: [UserRole.Cashier, UserRole.Manager, UserRole.SuperAdmin],
  },
  // SuperAdmin only (top admin)
  { resource: 'users', action: 'manage', roles: [UserRole.SuperAdmin] },
  { resource: 'roles', action: 'manage', roles: [UserRole.SuperAdmin] },
  { resource: 'system', action: 'settings', roles: [UserRole.SuperAdmin] },
  { resource: 'reports', action: 'view', roles: [UserRole.SuperAdmin, UserRole.Manager] },
  { resource: 'audit', action: 'view', roles: [UserRole.SuperAdmin, UserRole.Manager] },
  { resource: 'demo', action: 'manage', roles: [UserRole.SuperAdmin] },
  { resource: 'hardware', action: 'manage', roles: [UserRole.SuperAdmin] },
  { resource: 'inventory', action: 'manage', roles: [UserRole.SuperAdmin] },
  { resource: 'finanzonline', action: 'manage', roles: [UserRole.SuperAdmin] },
  { resource: 'backup', action: 'create', roles: [UserRole.SuperAdmin] },
  // Manager
  { resource: 'staff', action: 'manage', roles: [UserRole.Manager] },
  { resource: 'schedule', action: 'view', roles: [UserRole.Manager] },
  { resource: 'schedule', action: 'update', roles: [UserRole.Manager] },
];
