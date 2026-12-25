namespace Quality.Tests.Integration;

/// <summary>R128 (L24): measurements that run only when a result file is named. They returned at once and counted as passed; now they
/// are reported as skipped, with the reason.</summary>
public static class Measuring
{
    public const string Off = "A measurement, not a check: it runs only when its result file is named (R124_LEAK, R124_LISTING, R124_MEASURE, R124_SURVEY).";
    private static bool Named(string variable) => Environment.GetEnvironmentVariable(variable) is { Length: > 0 };
    public static bool R124_LEAK => Named(nameof(R124_LEAK));
    public static bool R124_LISTING => Named(nameof(R124_LISTING));
    public static bool R124_MEASURE => Named(nameof(R124_MEASURE));
    public static bool R124_SURVEY => Named(nameof(R124_SURVEY));
}
