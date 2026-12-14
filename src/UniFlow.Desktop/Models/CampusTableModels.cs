using System.Globalization;

namespace UniFlow.Desktop.Models;

public sealed record CampusSortOption(string Key, string Label);

public sealed record TimetableSlotRow(string TimeRange, IReadOnlyList<CampusRow> Lundi, IReadOnlyList<CampusRow> Mardi, IReadOnlyList<CampusRow> Mercredi, IReadOnlyList<CampusRow> Jeudi, IReadOnlyList<CampusRow> Vendredi, IReadOnlyList<CampusRow> Samedi);

public static class CampusTableHelper
{
    private static readonly StringComparer French = StringComparer.Create(CultureInfo.GetCultureInfo("fr-FR"), true);
    public static int ParseTimeMinutes(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return 9999;
        var m = System.Text.RegularExpressions.Regex.Match(raw, @"(?<h>\d{1,2})[:hH](?<m>\d{2})");
        return m.Success && int.TryParse(m.Groups["h"].Value, out var h) && int.TryParse(m.Groups["m"].Value, out var min) && h < 24 && min < 60 ? h * 60 + min : 9999;
    }
    public static int WeekdayIndex(CampusRow row)
    {
        var day = row.DayDisplay.Trim();
        var index = day.ToLowerInvariant() switch { "lundi" => 0, "mardi" => 1, "mercredi" => 2, "jeudi" => 3, "vendredi" => 4, "samedi" => 5, "dimanche" => 6, _ => -1 };
        if (index >= 0) return index;
        return int.TryParse(day, out var numeric) && numeric is >= 1 and <= 7 ? numeric - 1 : 99;
    }
    public static IReadOnlyList<TimetableSlotRow> BuildWeeklyMatrix(IEnumerable<CampusRow> rows)
    {
        var all = rows.ToList();
        var slots = all.GroupBy(r => r.TimeRangeDisplay, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => ParseTimeMinutes(g.Key)).ThenBy(g => g.Key, French).ToList();
        return slots.Select(g => new TimetableSlotRow(g.Key,
            ForDay(g, 0), ForDay(g, 1), ForDay(g, 2), ForDay(g, 3), ForDay(g, 4), ForDay(g, 5))).ToList();
    }
    private static IReadOnlyList<CampusRow> ForDay(IEnumerable<CampusRow> rows, int day) => rows.Where(r => WeekdayIndex(r) == day).ToList();
    public static IReadOnlyList<CampusRow> SortRows(IEnumerable<CampusRow> rows, string? sortKey, bool descending)
    {
        Func<CampusRow, string> key = (sortKey ?? "default").ToLowerInvariant() switch
        {
            "schedule" => r => $"{WeekdayIndex(r):D2}-{ParseTimeMinutes(r.TimeRangeDisplay):D4}", "title" => r => r.CourseNameDisplay,
            "code" => r => r.CourseCode, "classroom" => r => r.ClassroomDisplay, "capacity" => r => r.CapacityDisplay,
            "level" => r => LevelRank(r.FieldValue("level")).ToString("D2", CultureInfo.InvariantCulture), "status" => r => r.Status ?? "", _ => r => r.Id
        };
        var list = rows.ToList();
        IOrderedEnumerable<CampusRow> ordered;
        if ((sortKey ?? "").Equals("capacity", StringComparison.OrdinalIgnoreCase))
            ordered = descending ? list.OrderByDescending(r => double.TryParse(r.CapacityDisplay, NumberStyles.Any, CultureInfo.InvariantCulture, out var n) ? n : double.NegativeInfinity)
                : list.OrderBy(r => double.TryParse(r.CapacityDisplay, NumberStyles.Any, CultureInfo.InvariantCulture, out var n) ? n : double.PositiveInfinity);
        else ordered = descending ? list.OrderByDescending(key, French) : list.OrderBy(key, French);
        return ordered.ToList();
    }
    private static int LevelRank(string level)
    {
        var normalized = level.Trim().ToUpperInvariant();
        var order = new[] { "L1", "L2", "L3", "M1", "M2", "D1", "D2", "D3" };
        var index = Array.IndexOf(order, normalized);
        return index < 0 ? 99 : index;
    }
    public static string ComputeScheduleSummary(IReadOnlyList<CampusRow> rows) =>
        $"{rows.Count} séances · {rows.Select(r => r.CourseCode).Where(v => v.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Count()} UE · {rows.Select(r => r.ClassroomDisplay).Where(v => v.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Count()} salles";
}
