using System.Collections.Concurrent;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace UniFlow.Desktop.Models;

public sealed record CampusUser(
    string Uid,
    string Email,
    string DisplayName,
    string FirstName,
    string LastName,
    string Role,
    string Status,
    string UniversityId,
    string FacultyId,
    string ProgramId,
    string Level,
    string StudentNumber,
    string Phone = "",
    string PhotoUrl = "")
{
    public bool IsActive => string.Equals(Status, "active", StringComparison.OrdinalIgnoreCase);
    public bool IsStaff => Role is "admin" or "teacher" or "delegate";

    public string Initials
    {
        get
        {
            var parts = DisplayName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "UF";
            if (parts.Length == 1) return parts[0][..Math.Min(2, parts[0].Length)].ToUpperInvariant();
            return $"{parts[0][0]}{parts[^1][0]}".ToUpperInvariant();
        }
    }

    public string ScopeLabel =>
        !string.IsNullOrWhiteSpace(ProgramId) && !string.IsNullOrWhiteSpace(Level)
            ? $"{ProgramId} · {Level}"
            : !string.IsNullOrWhiteSpace(FacultyId) ? FacultyId : UniversityId;
}

public enum StatusTone
{
    Neutral,
    Success,
    Warning,
    Danger
}

public sealed record CampusFieldItem(string Key, string Value);

public sealed record CampusRow(
    string Id,
    string Title,
    string Subtitle,
    string? Status,
    IReadOnlyDictionary<string, string> Fields)
{
    public string FieldValue(string key) => Fields.TryGetValue(key, out var value) ? value : string.Empty;
    public string SourceCollection => FieldValue("__collection");
    public string CollectionLabel => string.IsNullOrWhiteSpace(SourceCollection) ? string.Empty : AdminValidationRules.LabelForCollection(SourceCollection);
    private string First(params string[] keys) => keys.Select(FieldValue).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? string.Empty;
    public string CourseCode => First("courseCode", "code");
    public string CourseNameDisplay => First("courseName", "name", "title") is { Length: > 0 } name ? name : Title;
    public string TimeRangeDisplay
    {
        get
        {
            var start = First("startsAt"); var end = First("endsAt");
            if (start.Length > 0 && end.Length > 0) return $"{start}–{end}";
            var range = FieldValue("timeRange");
            return string.IsNullOrWhiteSpace(range) ? "Horaire à confirmer" : range;
        }
    }
    public string DayDisplay => First("day", "weekday");
    public string SessionType => string.IsNullOrWhiteSpace(FieldValue("type")) ? "CM" : FieldValue("type").ToUpperInvariant();
    public string ClassroomDisplay => First("classroom", "code");
    public string TeachersDisplay => First("teachers", "teacher");
    public string FacultyCodeDisplay => First("facultyId", "faculty").ToUpperInvariant();
    public string ScopeDisplay => string.Join(" · ", new[] { First("facultyId", "faculty"), First("programId", "program"), First("level") }.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.ToUpperInvariant()));
    public string EditionDisplay => string.Join(" · ", new[] { First("academicYear", "edition", "schoolYear"), First("semester") }.Where(v => !string.IsNullOrWhiteSpace(v)));
    public string KindDisplay => FieldValue("kind");
    public string CapacityDisplay => FieldValue("capacity");
    public string BuildingDisplay => FieldValue("building");
    public string PrimaryBadge => !string.IsNullOrWhiteSpace(CourseCode) ? CourseCode : !string.IsNullOrWhiteSpace(KindDisplay) ? KindDisplay : Id;
    public string SecondaryMeta => string.Join(" · ", new[] { TeachersDisplay, ClassroomDisplay, BuildingDisplay, FieldValue("email"), First("date", "createdAt") }.Where(v => !string.IsNullOrWhiteSpace(v)));
    public bool IsCm => SessionType == "CM";
    public bool IsTd => SessionType == "TD";
    public bool IsTp => SessionType == "TP";
    public bool IsOptionalSession => bool.TryParse(FieldValue("isOptional"), out var optional) && optional || FieldValue("isOptional").Equals("Oui", StringComparison.OrdinalIgnoreCase) || FieldValue("optional").Equals("true", StringComparison.OrdinalIgnoreCase);

    public StatusTone Tone => CampusContract.ClassifyStatus(Status);
    public bool HasStatus => !string.IsNullOrWhiteSpace(Status);
    public bool IsSuccessStatus => HasStatus && Tone == StatusTone.Success;
    public bool IsWarningStatus => HasStatus && Tone == StatusTone.Warning;
    public bool IsDangerStatus => HasStatus && Tone == StatusTone.Danger;
    public bool IsNeutralStatus => HasStatus && Tone == StatusTone.Neutral;

    public IReadOnlyList<CampusFieldItem> DisplayFields =>
        Fields
            .Where(kv => !CampusContract.HiddenDisplayFields.Contains(kv.Key) && !string.IsNullOrWhiteSpace(kv.Value))
            .Take(6)
            .Select(kv => new CampusFieldItem(kv.Key, kv.Value))
            .ToList();

    public bool HasDisplayFields => DisplayFields.Count > 0;
}

public sealed record QueryFilter(string Field, object Value);

public sealed record CampusQueryPlan(string Collection, IReadOnlyList<QueryFilter> Filters);

public sealed record CampusModuleItem(
    string Key,
    string Label,
    string Section,
    string Description,
    string? Collection,
    string IconAsset = "dashboard.png")
{
    private static readonly ConcurrentDictionary<string, Bitmap?> IconCache = new(StringComparer.OrdinalIgnoreCase);

    public Bitmap? IconBitmap => IconCache.GetOrAdd(IconAsset, static asset =>
    {
        try
        {
            var uri = new Uri($"avares://UniFlow.Desktop/Assets/icons/{asset}");
            using var stream = AssetLoader.Open(uri);
            return new Bitmap(stream);
        }
        catch
        {
            return null;
        }
    });
}

public static class CampusContract
{
    public static readonly IReadOnlySet<string> AllowedCollections = new HashSet<string>(StringComparer.Ordinal)
    {
        "academic_courses",
        "academic_schedules",
        "academic_enrollments",
        "academic_assignments",
        "academic_submissions",
        "academic_grades",
        "attendance_sessions",
        "attendance_records",
        "classrooms",
        "notifications",
        "academic_library",
        "tuition_payments",
        "scholarships",
        "users"
    };

    public static readonly IReadOnlySet<string> ReservedSubmissionFields = new HashSet<string>(StringComparer.Ordinal)
    {
        "studentUid", "universityId", "createdAt", "updatedAt", "role", "status", "uid"
    };

    public static readonly IReadOnlySet<string> HiddenDisplayFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "id", "uid", "studentUid", "universityId", "programId", "facultyId",
        "photoUrl", "fileUrl", "createdAt", "updatedAt", "submittedAt", "title", "name", "status", "__collection"
    };

    public static StatusTone ClassifyStatus(string? status)
    {
        var normalized = (status ?? string.Empty).Trim().ToLowerInvariant();
        return normalized switch
        {
            "active" or "approved" or "paid" or "present" or "published" or "validated" => StatusTone.Success,
            "pending" or "late" or "submitted" or "draft" => StatusTone.Warning,
            "suspended" or "rejected" or "absent" or "overdue" => StatusTone.Danger,
            _ => StatusTone.Neutral
        };
    }

    public static string NormalizeRole(string? raw) =>
        (raw ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "delegate" => "delegate",
            "teacher" => "teacher",
            "admin" => "admin",
            _ => "student"
        };

    /// <summary>
    /// Construit le plan de requête Firestore aligné avec <c>firestore.rules</c>.
    /// </summary>
    public static CampusQueryPlan BuildQueryPlan(string collection, CampusUser user)
    {
        if (!AllowedCollections.Contains(collection))
            throw new InvalidOperationException($"Collection hors contrat campus : {collection}");
        if (string.IsNullOrWhiteSpace(user.Uid))
            throw new InvalidOperationException("UID Firebase manquant pour la session.");

        var role = NormalizeRole(user.Role);
        var staff = role is "admin" or "teacher" or "delegate";
        var filters = new List<QueryFilter>();

        void RequireUniversity()
        {
            if (string.IsNullOrWhiteSpace(user.UniversityId))
                throw new InvalidOperationException("Le profil actif ne contient pas d’identifiant universitaire (universityId).");
            filters.Add(new QueryFilter("universityId", user.UniversityId));
        }

        switch (collection)
        {
            case "users":
                if (role != "admin")
                    throw new UnauthorizedAccessException("L’annuaire complet est réservé aux administrateurs campus.");
                RequireUniversity();
                break;

            case "academic_courses":
            case "academic_schedules":
            case "academic_assignments":
                RequireUniversity();
                if (!staff)
                    filters.Add(new QueryFilter("isPublished", true));
                break;

            case "academic_enrollments":
            case "academic_submissions":
            case "academic_grades":
            case "attendance_records":
                if (staff) RequireUniversity();
                else filters.Add(new QueryFilter("studentUid", user.Uid));
                break;

            case "attendance_sessions":
            case "classrooms":
                RequireUniversity();
                break;

            case "notifications":
                filters.Add(new QueryFilter("recipientUid", user.Uid));
                break;

            case "academic_library":
            case "scholarships":
                RequireUniversity();
                filters.Add(new QueryFilter("isPublished", true));
                break;

            case "tuition_payments":
                if (role == "admin") RequireUniversity();
                else if (role == "student") filters.Add(new QueryFilter("studentUid", user.Uid));
                else throw new UnauthorizedAccessException("Les dossiers de frais sont réservés aux étudiants concernés et aux administrateurs.");
                break;

            default:
                throw new InvalidOperationException($"Collection non prise en charge : {collection}");
        }

        return new CampusQueryPlan(collection, filters);
    }
}
