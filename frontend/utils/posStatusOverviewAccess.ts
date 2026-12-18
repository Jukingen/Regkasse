import { hasPermission, type PosPermissionUser } from './posPermissions';

const OVERVIEW_ROLES = ['Cashier', 'Waiter', 'Manager', 'SuperAdmin'] as const;

/** True when the current route is the kitchen display (tab or screen). */
export function isKitchenDisplayRoute(segments: readonly string[]): boolean {
  return segments.some(
    (segment) => segment === 'kitchen-display' || segment.endsWith('/kitchen-display')
  );
}

/**
 * GET /api/pos/status/overview requires cart.view. The kitchen display does not use that
 * snapshot, and calling it there logs a 403 for sessions that are not on the register.
 */
export function shouldLoadPosStatusOverview(
  user: (PosPermissionUser & { id?: string; mustChangePasswordOnNextLogin?: boolean }) | null | undefined,
  segments: readonly string[]
): boolean {
  if (!user?.id || user.mustChangePasswordOnNextLogin) return false;
  if (isKitchenDisplayRoute(segments)) return false;
  if (hasPermission(user, 'cart.view')) return true;
  const roles = [user.role, ...(user.roles ?? [])];
  return roles.some((role) =>
    OVERVIEW_ROLES.some((allowed) => allowed.toLowerCase() === (role ?? '').toLowerCase())
  );
}
