namespace UniFlow.Desktop.Models;

public sealed record AdminValidationAction(string Id, string Label, bool IsPositive, bool IsDanger, IReadOnlyDictionary<string, object> Patch, string NotifyTitle, string NotifyMessage);

public static class AdminValidationRules
{
    public static readonly HashSet<string> AllowedUserUpdateKeys = new(StringComparer.Ordinal)
    {
        "displayName", "firstName", "lastName", "phone", "photoUrl", "facultyId", "programId", "level", "studentNumber", "role", "status"
    };
    public static IReadOnlyList<string> AllowedRoles { get; } = ["student", "delegate", "teacher", "admin"];
    public static IReadOnlyList<string> ValidatableCollections { get; } =
    ["academic_enrollments", "users", "tuition_payments", "academic_submissions", "academic_grades", "academic_courses", "academic_schedules", "academic_assignments", "attendance_records", "attendance_sessions", "classrooms", "scholarships", "academic_library"];

    public static string LabelForCollection(string? collection) => collection switch
    {
        "academic_enrollments" => "Inscriptions", "users" => "Comptes", "tuition_payments" => "Paiements",
        "academic_submissions" => "Rendus", "academic_grades" => "Notes", "academic_courses" => "Cours",
        "academic_schedules" => "Emplois du temps", "academic_assignments" => "Devoirs", "attendance_records" => "Présences",
        "attendance_sessions" => "Séances d'appel", "classrooms" => "Salles", "scholarships" => "Bourses",
        "academic_library" => "Bibliothèque", _ => collection ?? string.Empty
    };

    public static bool IsPublishedFlag(CampusRow row)
    {
        var value = row.FieldValue("isPublished").Trim().ToLowerInvariant();
        return value is "oui" or "true";
    }

    public static bool IsPending(CampusRow row, string collection)
    {
        var status = (row.Status ?? string.Empty).Trim().ToLowerInvariant();
        return status is "pending" or "submitted" or "draft"
            || (collection is "academic_courses" or "academic_schedules" or "academic_assignments") && !IsPublishedFlag(row);
    }

    public static Dictionary<string, object> SanitizeUserPatch(IReadOnlyDictionary<string, object> patch)
    {
        if (patch.Count == 0 || patch.Keys.Any(key => !AllowedUserUpdateKeys.Contains(key)))
            throw new ArgumentException("Le patch utilisateur est vide ou contient un champ interdit.", nameof(patch));
        var result = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var (key, value) in patch)
        {
            if (value is null) continue;
            if (key is "role" or "status")
            {
                var normalized = value.ToString()?.Trim().ToLowerInvariant() ?? string.Empty;
                if (key == "role" && !AllowedRoles.Contains(normalized, StringComparer.Ordinal))
                    throw new ArgumentException("Rôle utilisateur invalide.", nameof(patch));
                result[key] = normalized;
            }
            else result[key] = value;
        }
        if (result.Count == 0) throw new ArgumentException("Le patch utilisateur ne contient aucune valeur.", nameof(patch));
        return result;
    }

    public static IReadOnlyDictionary<string, object> ValidatePatchForCollection(string collection, string targetDocId, IReadOnlyDictionary<string, object> patch, string actorUid, string? targetUidField = null)
    {
        IReadOnlyDictionary<string, object> safePatch = patch;
        if (collection == "users")
        {
            safePatch = SanitizeUserPatch(patch);
            var self = string.Equals(targetDocId, actorUid, StringComparison.Ordinal)
                || (!string.IsNullOrWhiteSpace(targetUidField) && string.Equals(targetUidField, actorUid, StringComparison.Ordinal));
            if (self && (safePatch.ContainsKey("role") || safePatch.TryGetValue("status", out var ownStatus) && Equals(ownStatus, "suspended")))
                throw new InvalidOperationException("Vous ne pouvez pas modifier votre propre rôle ni suspendre votre compte.");
        }
        if ((collection is "scholarships" or "academic_library") && patch.TryGetValue("isPublished", out var pub)
            && (pub is false || string.Equals(pub?.ToString()?.Trim(), "false", StringComparison.OrdinalIgnoreCase) || string.Equals(pub?.ToString()?.Trim(), "non", StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("La dépublication de cette collection est interdite.", nameof(patch));
        return safePatch;
    }

    public static IReadOnlyList<AdminValidationAction> GetActions(string collection, CampusRow row, string actorRole, string actorUid)
    {
        var role = CampusContract.NormalizeRole(actorRole);
        var admin = role == "admin"; var teacher = role == "teacher"; var del = role == "delegate";
        if (collection == "users" && (row.Id == actorUid || row.FieldValue("uid") == actorUid)) return [];
        var actions = new List<AdminValidationAction>();
        void Status(string id, string label, string target, bool danger = false)
        {
            if ((row.Status ?? string.Empty).Trim().ToLowerInvariant() == target) return;
            actions.Add(new(id, label, !danger, danger, new Dictionary<string, object> { ["status"] = target }, label, $"{row.Title} : {label.ToLowerInvariant()}"));
        }
        switch (collection)
        {
            case "users" when admin: Status("activate", "Activer", "active"); Status("suspend", "Suspendre", "suspended", true); break;
            case "academic_enrollments" when admin: Status("approve", "Approuver", "approved"); Status("pending", "En attente", "pending"); Status("reject", "Rejeter", "rejected", true); break;
            case "tuition_payments" when admin: Status("paid", "Valider paiement", "paid"); Status("overdue", "En retard", "overdue", true); Status("reject", "Rejeter", "rejected", true); break;
            case "academic_grades" when admin || teacher: Status("validate", "Valider", "validated"); Status("publish", "Publier", "published"); Status("draft", "Brouillon", "draft"); break;
            case "academic_submissions" when admin || teacher: Status("validate", "Valider rendu", "validated"); Status("late", "En retard", "late", true); Status("reject", "Rejeter", "rejected", true); break;
            case "academic_courses" or "academic_schedules" or "academic_assignments" when admin || teacher:
                actions.Add(new(IsPublishedFlag(row) ? "unpublish" : "publish", IsPublishedFlag(row) ? "Dépublier" : "Publier", !IsPublishedFlag(row), IsPublishedFlag(row), new Dictionary<string, object> { ["isPublished"] = !IsPublishedFlag(row), ["status"] = IsPublishedFlag(row) ? "draft" : "published" }, IsPublishedFlag(row) ? "Dépublication" : "Publication", $"{row.Title} : {(IsPublishedFlag(row) ? "dépublié" : "publié")}")); break;
            case "attendance_records" when admin || teacher || del: Status("present", "Présent", "present"); Status("late", "En retard", "late"); Status("absent", "Absent", "absent", true); break;
            case "attendance_sessions" when admin || teacher || del: Status("validate", "Valider / Clôturer", "validated"); Status("reopen", "Réouvrir", "active"); break;
            case "classrooms" when admin: Status("activate", "Activer", "active"); Status("suspend", "Suspendre", "suspended", true); break;
            case "scholarships" or "academic_library" when admin: Status("publish", "Publier", "published"); Status("activate", "Activer", "active"); Status("archive", "Archiver", "archived", true); break;
        }
        return actions;
    }
}
