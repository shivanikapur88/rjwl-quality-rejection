using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Quality.Api.Infrastructure;

/// <summary>R128: every date and month a request names lies in a range the calendar can work with. 0001-01-01 and 9999-12-31 are valid
/// dates, and "the day before" or "the next month" of them is not: they answered "something went wrong" (500).</summary>
public sealed class RequestBounds : IActionFilter
{
    private static readonly DateOnly First = new(2000, 1, 1), Last = new(2199, 12, 31);

    public void OnActionExecuting(ActionExecutingContext ctx)
    {
        if (ctx.ActionArguments.Any(a => Outside(a.Key, a.Value, 2)))
            ctx.Result = new ObjectResult(new ProblemDetails { Status = 400, Title = "Choose a date between 2000 and 2199.", Extensions = { ["code"] = "date_out_of_bounds" } }) { StatusCode = 400 };
    }

    public void OnActionExecuted(ActionExecutedContext ctx) { }

    private static bool Outside(string name, object? value, int depth) => value switch
    {
        null => false,
        DateOnly d => d < First || d > Last,
        DateTime t => t.Year < First.Year || t.Year > Last.Year,
        DateTimeOffset t => t.Year < First.Year || t.Year > Last.Year,
        string s => name.Equals("month", StringComparison.OrdinalIgnoreCase) && s.Length == 7 && s[4] == '-' && int.TryParse(s.AsSpan(0, 4), out var year) && (year < First.Year || year > Last.Year),
        _ => depth > 0 && value.GetType() is { IsPrimitive: false, IsEnum: false } type && type.Namespace?.StartsWith("Quality.", StringComparison.Ordinal) == true
             && type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Any(p => p.GetIndexParameters().Length == 0 && Outside(p.Name, p.GetValue(value), depth - 1)),
    };
}
