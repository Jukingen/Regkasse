const MANAGER_ROLES = new Set(['manager', 'superadmin']);

/** Cashiers see Nacherfassung while an outage is active. Managers always can re-enter paper receipts. */
export function canOpenManualSale(
  outageActive: boolean,
  role?: string | null,
  roles?: readonly string[] | null
): boolean {
  if (outageActive) return true;
  const names = [role, ...(roles ?? [])]
    .filter((value): value is string => typeof value === 'string' && value.length > 0)
    .map((value) => value.toLowerCase());
  return names.some((name) => MANAGER_ROLES.has(name));
}
