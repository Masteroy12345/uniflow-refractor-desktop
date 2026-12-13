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

public sealed record CampusRow(
    string Id,
    string Title,
    string Subtitle,
    string? Status,
    IReadOnlyDictionary<string, string> Fields);

public sealed record QueryFilter(string Field, object Value);

public sealed record CampusQueryPlan(string Collection, IReadOnlyList<QueryFilter> Filters);

public sealed record CampusModuleItem(
    string Key,
    string Label,
    string Section,
    string Description,
    string? Collection);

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
