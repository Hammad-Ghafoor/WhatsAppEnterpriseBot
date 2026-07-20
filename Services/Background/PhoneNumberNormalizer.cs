using System.Text.RegularExpressions;
using WhatsAppEnterpriseBot.Models.Attributes;

namespace WhatsAppEnterpriseBot.Services.Background;

/// <summary>
/// Normalizes inbound WhatsApp identifiers to strict E.164 format.
/// </summary>
public static partial class PhoneNumberNormalizer
{
    public static string ToE164(string phone)
    {
        var trimmed = phone.Trim();
        return trimmed.StartsWith('+') ? trimmed : $"+{trimmed}";
    }

    /// <summary>
    /// Strips '+' characters for database lookups when tenants are stored without E.164 prefix.
    /// </summary>
    public static string ToStorageFormat(string phone) =>
        phone.Replace("+", string.Empty).Trim();

    public static bool IsValidE164(string phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return false;
        }

        var normalized = ToE164(phone);
        return normalized.Length <= E164PhoneAttribute.MaxLength
            && E164Regex().IsMatch(normalized);
    }

    [GeneratedRegex(E164PhoneAttribute.Pattern, RegexOptions.CultureInvariant)]
    private static partial Regex E164Regex();
}
