using System.Globalization;
using Quality.Core.Services;

namespace Quality.Api.Infrastructure;

/// <summary>
/// R61 (Astra R60, reviewer note): the report settings read at start-up. <c>Reports:SettingNotRejectionFrom</c> absent (or blank)
/// keeps the plant rule date (<see cref="ReportOptions.PlantRuleDate"/>). A value that is present but is not a date in the form
/// yyyy-MM-dd stops start-up with a message naming the key, as an invalid Register:ShiftMap key does (R60): a silent fall-back
/// would move the machine-setting rule to a day nobody chose. The form is fixed so that 07/12/2026 is not read as 12 July.
/// </summary>
public static class ReportSettings
{
    public const string SettingNotRejectionFromKey = "Reports:SettingNotRejectionFrom";

    public static ReportOptions Options(string? settingNotRejectionFrom)
    {
        if (string.IsNullOrWhiteSpace(settingNotRejectionFrom)) return ReportOptions.Default;
        if (DateOnly.TryParseExact(settingNotRejectionFrom.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from))
            return new ReportOptions(from);
        throw new InvalidOperationException(
            $"{SettingNotRejectionFromKey} = '{settingNotRejectionFrom}' is not a date in the form yyyy-MM-dd (for example {ReportOptions.PlantRuleDate:yyyy-MM-dd}). " +
            $"Correct it, or remove it to use the plant rule date {ReportOptions.PlantRuleDate:yyyy-MM-dd}.");
    }
}
