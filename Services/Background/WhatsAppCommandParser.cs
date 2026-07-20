using System.Globalization;
using System.Text.RegularExpressions;

namespace WhatsAppEnterpriseBot.Services.Background;

/// <summary>
/// High-performance compiled RegEx command parser for WhatsApp POS syntax (PRD Section 4).
/// </summary>
public static partial class WhatsAppCommandParser
{
    [GeneratedRegex(@"^Activate\s+(.+)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ActivateRegex();

    [GeneratedRegex(@"^Bill\s+(.+),\s*Qty:\s*(\d+),\s*(.+)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex BillRegex();

    [GeneratedRegex(
        @"^Report\s*,\s*From:\s*(\d{4}-\d{2}-\d{2})\s*,\s*To:\s*(\d{4}-\d{2}-\d{2})\s*$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ReportRegex();

    public static bool TryParseReport(string messageBody, out DateTime fromDate, out DateTime toDate)
    {
        fromDate = default;
        toDate = default;

        var match = ReportRegex().Match(messageBody.Trim());
        if (!match.Success)
        {
            return false;
        }

        if (!DateTime.TryParseExact(
                match.Groups[1].Value,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out fromDate))
        {
            return false;
        }

        if (!DateTime.TryParseExact(
                match.Groups[2].Value,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out toDate))
        {
            return false;
        }

        fromDate = DateTime.SpecifyKind(fromDate.Date, DateTimeKind.Utc);
        toDate = DateTime.SpecifyKind(toDate.Date, DateTimeKind.Utc);
        return true;
    }

    public static bool TryParseRegister(string messageBody, out string businessName, out string ownerName)
    {
        businessName = string.Empty;
        ownerName = string.Empty;

        var trimmed = messageBody.Trim();
        if (!trimmed.StartsWith("Register", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var parts = trimmed.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3)
        {
            return false;
        }

        if (!parts[0].Equals("Register", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        ownerName = parts[^1].Trim();
        businessName = string.Join(", ", parts.Skip(1).Take(parts.Length - 2)).Trim();

        if (businessName.Length is 0 or > 150)
        {
            return false;
        }

        if (ownerName.Length is 0 or > 100)
        {
            return false;
        }

        return true;
    }

    public static bool TryParseActivate(string messageBody, out string activationToken)
    {
        activationToken = string.Empty;
        var match = ActivateRegex().Match(messageBody.Trim());
        if (!match.Success)
        {
            return false;
        }

        activationToken = match.Groups[1].Value.Trim();
        return activationToken.Length > 0;
    }

    public static bool TryParseBill(
        string messageBody,
        out string productName,
        out int quantity,
        out string customerPhone)
    {
        productName = string.Empty;
        quantity = 0;
        customerPhone = string.Empty;

        var match = BillRegex().Match(messageBody.Trim());
        if (!match.Success)
        {
            return false;
        }

        productName = match.Groups[1].Value.Trim();
        if (!int.TryParse(match.Groups[2].Value, out quantity) || quantity < 1)
        {
            return false;
        }

        customerPhone = match.Groups[3].Value.Trim();
        return productName.Length > 0 && customerPhone.Length > 0;
    }
}
