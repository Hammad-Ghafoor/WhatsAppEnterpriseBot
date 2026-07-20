using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace WhatsAppEnterpriseBot.Models.Attributes;

/// <summary>
/// Validates tenant currency codes/symbols supported by the multi-currency billing engine.
/// Monetary amounts on Products and Invoices are always stored in the owning tenant's currency.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed partial class SupportedCurrencyAttribute : ValidationAttribute
{
    /// <summary>
    /// ISO 4217 codes and common display symbols referenced in the PRD.
    /// </summary>
    public const string Pattern = @"^(PKR|USD|GBP|EUR|AED|SAR|INR|CAD|AUD|BHD|QAR|KWD|OMR|JPY|CNY|\$|£|€|₹)$";

    public const int MaxLength = 10;

    public const string Default = "PKR";

    public SupportedCurrencyAttribute()
        : base($"Currency must be a supported ISO 4217 code or symbol. Default is {Default}.")
    {
    }

    public override bool IsValid(object? value)
    {
        if (value is null)
        {
            return true;
        }

        if (value is not string currency)
        {
            return false;
        }

        if (currency.Length is 0 or > MaxLength)
        {
            return false;
        }

        return SupportedCurrencyRegex().IsMatch(currency);
    }

    [GeneratedRegex(Pattern, RegexOptions.CultureInvariant)]
    private static partial Regex SupportedCurrencyRegex();
}
