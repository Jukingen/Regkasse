using Microsoft.AspNetCore.Authorization;

namespace KasseAPI_Final.Authorization;

/// <summary>
/// Same permission policy as <see cref="HasPermissionAttribute"/>, plus a short-lived
/// <c>X-Pos-Pin-Override</c> token that can satisfy the policy on PIN-gated POS routes.
/// Non-gated endpoints keep <see cref="HasPermissionAttribute"/> and are not affected.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
public sealed class PosPinOverrideAttribute : HasPermissionAttribute
{
    public PosPinOverrideAttribute(string permission)
        : base(permission)
    {
    }
}
