using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace KasseAPI_Final.Services.DataDeletion;

/// <summary>
/// Strips names, emails, phones, and addresses from audit JSON and free text.
/// Leaves amounts and other non-identity values in place.
/// </summary>
internal static partial class GdprPayloadRedactor
{
    public const string Redacted = "[redacted]";

    private static readonly HashSet<string> IdentityKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "email",
        "firstname",
        "lastname",
        "surname",
        "name",
        "username",
        "phone",
        "phonenumber",
        "address",
        "customername",
        "customeremail",
        "customerphone",
        "customeraddress",
        "iban",
        "taxnumber",
        "notes",
        "actorname",
        "actor_name",
    };

    /// <summary>
    /// PII field names stored as <c>Field</c> values in <c>AuditLog.Changes</c>
    /// (see <c>UserAuditDiffHelper.AllowedKeys</c>). Role / IsActive / IsDemo stay.
    /// </summary>
    private static readonly HashSet<string> ChangesPiiFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "Email",
        "FirstName",
        "LastName",
        "UserName",
    };

    public static string? RedactJson(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
            return payload;

        try
        {
            var node = JsonNode.Parse(payload);
            if (node == null)
                return RedactFreeText(payload);
            RedactNode(node);
            return node.ToJsonString();
        }
        catch (JsonException)
        {
            return RedactFreeText(payload);
        }
    }

    public static string? RedactFreeText(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return value;
        if (value.Contains('@', StringComparison.Ordinal))
            return EmailPattern().Replace(value, Redacted);
        return value;
    }

    /// <summary>
    /// Redacts PII values in a structured audit diff array
    /// <c>[{ Field, OldValue, NewValue }]</c>. Identity lives in the Field value,
    /// so <see cref="RedactJson"/> key matching is not sufficient.
    /// </summary>
    public static string? RedactChanges(string? changes)
    {
        if (string.IsNullOrWhiteSpace(changes))
            return changes;

        try
        {
            var node = JsonNode.Parse(changes);
            if (node is not JsonArray array)
                return RedactFreeText(changes);

            foreach (var item in array)
            {
                if (item is not JsonObject obj)
                    continue;

                var field = ReadPropertyStringIgnoreCase(obj, "Field");
                if (field == null || !ChangesPiiFields.Contains(field))
                    continue;

                SetPropertyRedactedIgnoreCase(obj, "OldValue");
                SetPropertyRedactedIgnoreCase(obj, "NewValue");
            }

            return array.ToJsonString();
        }
        catch (JsonException)
        {
            return RedactFreeText(changes);
        }
    }

    private static string? ReadPropertyStringIgnoreCase(JsonObject obj, string name)
    {
        foreach (var prop in obj)
        {
            if (!string.Equals(prop.Key, name, StringComparison.OrdinalIgnoreCase))
                continue;
            if (prop.Value is JsonValue value && value.TryGetValue<string>(out var text))
                return text;
            return prop.Value?.ToString();
        }

        return null;
    }

    private static void SetPropertyRedactedIgnoreCase(JsonObject obj, string name)
    {
        foreach (var prop in obj.ToList())
        {
            if (!string.Equals(prop.Key, name, StringComparison.OrdinalIgnoreCase))
                continue;
            obj[prop.Key] = Redacted;
            return;
        }

        obj[name] = Redacted;
    }

    private static void RedactNode(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var prop in obj.ToList())
                {
                    if (IdentityKeys.Contains(prop.Key))
                        obj[prop.Key] = Redacted;
                    else
                        RedactNode(prop.Value);
                }
                break;
            case JsonArray array:
                foreach (var item in array)
                    RedactNode(item);
                break;
            case JsonValue value when value.TryGetValue<string>(out var text) && text.Contains('@', StringComparison.Ordinal):
                value.ReplaceWith(EmailPattern().Replace(text, Redacted));
                break;
        }
    }

    [GeneratedRegex(@"[A-Z0-9._%+\-]+@[A-Z0-9.\-]+\.[A-Z]{2,}", RegexOptions.IgnoreCase)]
    private static partial Regex EmailPattern();
}
