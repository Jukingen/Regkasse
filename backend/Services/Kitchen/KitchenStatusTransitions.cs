using System.Security.Claims;
using KasseAPI_Final.Authorization;
using KasseAPI_Final.Models;

namespace KasseAPI_Final.Services.Kitchen;

public enum KitchenTransitionKind
{
    Allow,
    Invalid,
    Forbidden,
}

/// <summary>
/// Caller rights for one kitchen status patch. Built from the POS principal.
/// </summary>
public readonly record struct KitchenActorAuthorization(
    bool CanUpdate,
    bool CanServe,
    bool CanRecallServed,
    bool CanCancel)
{
    public static KitchenActorAuthorization FromPrincipal(ClaimsPrincipal user)
    {
        var super = PermissionClaimHelper.IsSuperAdminPrincipal(user);
        var canUpdate = super || PermissionClaimHelper.PrincipalHasAppPermission(user, AppPermissions.KitchenUpdate);
        var canServe = super || PermissionClaimHelper.PrincipalHasAppPermission(user, AppPermissions.KitchenServe);
        var canCancel = super
            || PermissionClaimHelper.PrincipalHasAppPermission(user, AppPermissions.PaymentCancel)
            || PermissionClaimHelper.PrincipalHasAppPermission(user, AppPermissions.OrderCancel);
        var recallRole = super || PermissionClaimHelper.GetRolesFromPrincipal(user).Any(role =>
            string.Equals(role, Roles.Kitchen, StringComparison.OrdinalIgnoreCase)
            || string.Equals(role, Roles.Manager, StringComparison.OrdinalIgnoreCase));
        return new KitchenActorAuthorization(canUpdate, canServe, canUpdate && recallRole, canCancel);
    }
}

public static class KitchenStatusTransitions
{
    public static KitchenTransitionKind EvaluateItem(
        KitchenOrderItemStatus from,
        KitchenOrderItemStatus to,
        KitchenActorAuthorization actor)
    {
        if (from == to || !IsAdjacentItem(from, to))
            return KitchenTransitionKind.Invalid;

        var forward = ForwardItem(from) == to;
        if (forward && from == KitchenOrderItemStatus.Ready && to == KitchenOrderItemStatus.Served)
            return actor.CanServe ? KitchenTransitionKind.Allow : KitchenTransitionKind.Forbidden;

        if (forward)
            return actor.CanUpdate ? KitchenTransitionKind.Allow : KitchenTransitionKind.Forbidden;

        if (from == KitchenOrderItemStatus.Served && to == KitchenOrderItemStatus.Ready)
            return actor.CanRecallServed ? KitchenTransitionKind.Allow : KitchenTransitionKind.Forbidden;

        return actor.CanUpdate ? KitchenTransitionKind.Allow : KitchenTransitionKind.Forbidden;
    }

    public static KitchenTransitionKind EvaluateOrder(
        KitchenOrderStatus from,
        KitchenOrderStatus to,
        KitchenActorAuthorization actor)
    {
        if (from == to
            || to == KitchenOrderStatus.Cancelled
            || to == KitchenOrderStatus.Completed
            || from == KitchenOrderStatus.Completed)
            return KitchenTransitionKind.Invalid;

        if (to == KitchenOrderStatus.Served)
        {
            if (from != KitchenOrderStatus.Ready)
                return KitchenTransitionKind.Invalid;
            return actor.CanServe ? KitchenTransitionKind.Allow : KitchenTransitionKind.Forbidden;
        }

        if (from == KitchenOrderStatus.Served && to == KitchenOrderStatus.Ready)
            return actor.CanRecallServed ? KitchenTransitionKind.Allow : KitchenTransitionKind.Forbidden;

        return actor.CanUpdate ? KitchenTransitionKind.Allow : KitchenTransitionKind.Forbidden;
    }

    private static bool IsAdjacentItem(KitchenOrderItemStatus from, KitchenOrderItemStatus to) =>
        ForwardItem(from) == to || ForwardItem(to) == from;

    private static KitchenOrderItemStatus? ForwardItem(KitchenOrderItemStatus status) => status switch
    {
        KitchenOrderItemStatus.Pending => KitchenOrderItemStatus.Preparing,
        KitchenOrderItemStatus.Preparing => KitchenOrderItemStatus.Ready,
        KitchenOrderItemStatus.Ready => KitchenOrderItemStatus.Served,
        _ => null,
    };
}
