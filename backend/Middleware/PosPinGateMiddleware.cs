using KasseAPI_Final.Authorization;
using KasseAPI_Final.Security;
using KasseAPI_Final.Services.PosPin;
using KasseAPI_Final.Tenancy;

namespace KasseAPI_Final.Middleware;

/// <summary>
/// Requires a short-lived POS PIN override token for tenant-configured gated actions.
/// FA <c>app_context=admin</c> traffic is not gated.
/// </summary>
public sealed class PosPinGateMiddleware
{
    private readonly RequestDelegate _next;

    public PosPinGateMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(
        HttpContext context,
        IPosPinService pinService,
        ICurrentTenantAccessor tenantAccessor)
    {
        if (HttpMethods.IsOptions(context.Request.Method)
            || context.User?.Identity?.IsAuthenticated != true)
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        var appContext = context.User.FindFirst(ClientAppPolicy.AppContextClaimType)?.Value
            ?? context.Request.Headers[ClientAppPolicy.AppContextHttpHeader].ToString();
        if (string.Equals(appContext, "admin", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        var action = pinService.ResolveRequiredAction(context.Request.Method, context.Request.Path);
        if (action is null || tenantAccessor.TenantId is not Guid tenantId)
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        var required = await pinService.GetRequiredActionsAsync(tenantId, context.RequestAborted).ConfigureAwait(false);
        if (!required.Contains(action, StringComparer.OrdinalIgnoreCase))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        var userId = context.User.GetActorUserId();
        var header = context.Request.Headers[PosPinService.OverrideHeaderName].ToString();
        if (!string.IsNullOrEmpty(userId)
            && pinService.TryValidateOverrideToken(header, tenantId, userId, out _))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new
        {
            message = "POS PIN override is required.",
            code = PosPinService.PinRequiredCode,
            action,
        }).ConfigureAwait(false);
    }
}
