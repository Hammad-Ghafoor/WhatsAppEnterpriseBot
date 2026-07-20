using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace WhatsAppEnterpriseBot.Models.Attributes;

/// <summary>
/// Validates phone numbers against strict ITU-T E.164 format (+[country code][subscriber number], max 15 digits).
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed partial class E164PhoneAttribute : ValidationAttribute
{
    /// <summary>
    /// ITU-T E.164: leading '+', first digit 1–9, total digits 2–15 after '+'.
    /// </summary>
    public const string Pattern = @"^\+[1-9]\d{1,14}$";

    public const int MaxLength = 30;

    public E164PhoneAttribute()
        : base("Phone number must be in strict E.164 format (e.g. +923001234567).")
    {
    }

    public override bool IsValid(object? value)
    {
        if (value is null)
        {
            return true;
        }

        if (value is not string phone)
        {
            return false;
        }

        if (phone.Length is 0 or > MaxLength)
        {
            return false;
        }

        return E164Regex().IsMatch(phone);
    }

    [GeneratedRegex(Pattern, RegexOptions.CultureInvariant)]
    private static partial Regex E164Regex();
}
