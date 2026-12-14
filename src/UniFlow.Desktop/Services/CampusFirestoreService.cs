using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using UniFlow.Desktop.Config;
using UniFlow.Desktop.Models;

namespace UniFlow.Desktop.Services;

/// <summary>
/// Client REST Cloud Firestore strictement aligné sur le contrat campus (<c>firestore.rules</c>).
/// Toutes les lectures passent par <c>documents:runQuery</c> avec limite 100 et filtres explicites.
/// </summary>
public sealed class CampusFirestoreService
{
    private const string FirestoreBase = "https://firestore.googleapis.com/v1/projects/";
    private readonly FirebaseAuthService _auth;
    private readonly HttpClient _http;

    public CampusFirestoreService(FirebaseAuthService auth, HttpClient? httpClient = null)
    {
        _auth = auth;
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
    }

    public async Task<IReadOnlyList<CampusRow>> ListAsync(string collection, CancellationToken ct = default)
    {
        var user = _auth.CurrentUser ?? throw new InvalidOperationException("Session utilisateur requise.");
        var plan = CampusContract.BuildQueryPlan(collection, user);
        var token = await _auth.GetValidIdTokenAsync(ct);

        var structuredQuery = BuildStructuredQuery(plan, MaxLimitForCollection(plan.Collection));
        var url = $"{FirestoreBase}{Uri.EscapeDataString(AppConfig.ProjectId)}/databases/(default)/documents:runQuery?key={Uri.EscapeDataString(AppConfig.ClientApiKey!)}";

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(structuredQuery.ToJsonString(), Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await _http.SendAsync(req, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Lecture Firestore ({collection}) refusée (HTTP {(int)response.StatusCode}) : {ExtractError(body)}");

        var rows = new List<CampusRow>();
        var array = JsonNode.Parse(body) as JsonArray;
        if (array is null) return rows;

        foreach (var entry in array)
        {
            var doc = entry?["document"];
            if (doc is null) continue;
            var name = doc["name"]?.GetValue<string>() ?? string.Empty;
            var id = name.Contains('/') ? name[(name.LastIndexOf('/') + 1)..] : name;
            var fields = DecodeFields(doc["fields"] as JsonObject);
            fields["__collection"] = plan.Collection;
            rows.Add(ToRow(id, fields));
        }

        return rows;
    }

    public async Task CreateSubmissionAsync(string assignmentId, string courseId, string text, string fileUrl = "", CancellationToken ct = default)
    {
        var user = _auth.CurrentUser ?? throw new InvalidOperationException("Session utilisateur requise.");
        if (CampusContract.NormalizeRole(user.Role) != "student")
            throw new UnauthorizedAccessException("Seul un compte étudiant actif peut soumettre un devoir.");
        if (string.IsNullOrWhiteSpace(user.UniversityId))
            throw new InvalidOperationException("Le profil actif ne contient pas d’université (universityId).");

        var token = await _auth.GetValidIdTokenAsync(ct);
        var now = DateTimeOffset.UtcNow.ToString("O");
        var payload = new JsonObject
        {
            ["fields"] = new JsonObject
            {
                ["studentUid"] = new JsonObject { ["stringValue"] = user.Uid },
                ["universityId"] = new JsonObject { ["stringValue"] = user.UniversityId },
                ["assignmentId"] = new JsonObject { ["stringValue"] = assignmentId.Trim() },
                ["courseId"] = new JsonObject { ["stringValue"] = courseId.Trim() },
                ["text"] = new JsonObject { ["stringValue"] = text.Trim() },
                ["fileUrl"] = new JsonObject { ["stringValue"] = fileUrl.Trim() },
                ["submittedAt"] = new JsonObject { ["timestampValue"] = now },
                ["createdAt"] = new JsonObject { ["timestampValue"] = now },
                ["updatedAt"] = new JsonObject { ["timestampValue"] = now }
            }
        };

        var url = $"{FirestoreBase}{Uri.EscapeDataString(AppConfig.ProjectId)}/databases/(default)/documents/academic_submissions?key={Uri.EscapeDataString(AppConfig.ClientApiKey!)}";
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await _http.SendAsync(req, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Envoi du rendu refusé (HTTP {(int)response.StatusCode}) : {ExtractError(body)}");
    }

    public static JsonObject BuildStructuredQuery(CampusQueryPlan plan, int limit = 100)
    {
        var query = new JsonObject
        {
            ["from"] = new JsonArray { new JsonObject { ["collectionId"] = plan.Collection } },
            ["limit"] = Math.Clamp(limit, 1, MaxLimitForCollection(plan.Collection))
        };

        if (plan.Filters.Count == 1)
        {
            query["where"] = FieldFilterNode(plan.Filters[0]);
        }
        else if (plan.Filters.Count > 1)
        {
            var filtersArray = new JsonArray();
            foreach (var f in plan.Filters) filtersArray.Add(FieldFilterNode(f));
            query["where"] = new JsonObject
            {
                ["compositeFilter"] = new JsonObject
                {
                    ["op"] = "AND",
                    ["filters"] = filtersArray
                }
            };
        }

        return new JsonObject { ["structuredQuery"] = query };
    }

    public static int MaxLimitForCollection(string collection) => collection switch
    {
        "academic_schedules" or "academic_courses" => 2500,
        "users" => 500,
        "academic_enrollments" or "academic_submissions" or "tuition_payments" => 300,
        "classrooms" => 250,
        "academic_grades" => 100,
        _ => 100
    };

    public static string BuildPatchUrl(string projectId, string collection, string docId, IEnumerable<string> fieldPaths, string apiKey)
    {
        var fields = fieldPaths.Append("updatedAt").Distinct(StringComparer.Ordinal);
        var masks = string.Join("&", fields.Select(field => $"updateMask.fieldPaths={Uri.EscapeDataString(field)}"));
        return $"{FirestoreBase}{Uri.EscapeDataString(projectId)}/databases/(default)/documents/{Uri.EscapeDataString(collection)}/{Uri.EscapeDataString(docId)}?{masks}&key={Uri.EscapeDataString(apiKey)}";
    }

    public async Task PatchDocumentAsync(string collection, string docId, IReadOnlyDictionary<string, object> patch, string? targetUidField = null, CancellationToken ct = default)
    {
        var user = _auth.CurrentUser ?? throw new InvalidOperationException("Session utilisateur requise.");
        var safePatch = AdminValidationRules.ValidatePatchForCollection(collection, docId, patch, user.Uid, targetUidField);
        var now = DateTimeOffset.UtcNow.ToString("O");
        var fields = new JsonObject();
        foreach (var (name, value) in safePatch) fields[name] = FirestoreValue(value);
        fields["updatedAt"] = new JsonObject { ["timestampValue"] = now };
        var token = await _auth.GetValidIdTokenAsync(ct);
        var url = BuildPatchUrl(AppConfig.ProjectId, collection, docId, safePatch.Keys, AppConfig.ClientApiKey!);
        using var req = new HttpRequestMessage(HttpMethod.Patch, url) { Content = new StringContent(new JsonObject { ["fields"] = fields }.ToJsonString(), Encoding.UTF8, "application/json") };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _http.SendAsync(req, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Mise à jour Firestore ({collection}/{docId}) refusée (HTTP {(int)response.StatusCode}) : {ExtractError(body)}");
    }

    public async Task TryNotifyStudentAsync(string? recipientUid, string title, string message, CancellationToken ct = default)
    {
        var user = _auth.CurrentUser;
        if (user is null || string.IsNullOrWhiteSpace(recipientUid) || string.IsNullOrWhiteSpace(user.UniversityId) || string.IsNullOrWhiteSpace(title)) return;
        try
        {
            var now = DateTimeOffset.UtcNow.ToString("O");
            var fields = new JsonObject
            {
                ["recipientUid"] = new JsonObject { ["stringValue"] = recipientUid },
                ["universityId"] = new JsonObject { ["stringValue"] = user.UniversityId },
                ["title"] = new JsonObject { ["stringValue"] = title },
                ["message"] = new JsonObject { ["stringValue"] = message ?? string.Empty },
                ["read"] = new JsonObject { ["booleanValue"] = false },
                ["createdAt"] = new JsonObject { ["timestampValue"] = now },
                ["createdBy"] = new JsonObject { ["stringValue"] = user.Uid }
            };
            var token = await _auth.GetValidIdTokenAsync(ct);
            var url = $"{FirestoreBase}{Uri.EscapeDataString(AppConfig.ProjectId)}/databases/(default)/documents/notifications?key={Uri.EscapeDataString(AppConfig.ClientApiKey!)}";
            using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(new JsonObject { ["fields"] = fields }.ToJsonString(), Encoding.UTF8, "application/json") };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await _http.SendAsync(req, ct);
        }
        catch { }
    }

    private static JsonObject FirestoreValue(object value) => value switch
    {
        bool b => new JsonObject { ["booleanValue"] = b },
        int i => new JsonObject { ["integerValue"] = i.ToString() },
        long l => new JsonObject { ["integerValue"] = l.ToString() },
        double d => new JsonObject { ["doubleValue"] = d },
        _ => new JsonObject { ["stringValue"] = value.ToString() ?? string.Empty }
    };

    private static JsonObject FieldFilterNode(QueryFilter filter)
    {
        var valueNode = filter.Value switch
        {
            bool b => new JsonObject { ["booleanValue"] = b },
            int i => new JsonObject { ["integerValue"] = i.ToString() },
            _ => new JsonObject { ["stringValue"] = filter.Value.ToString() ?? string.Empty }
        };

        return new JsonObject
        {
            ["fieldFilter"] = new JsonObject
            {
                ["field"] = new JsonObject { ["fieldPath"] = filter.Field },
                ["op"] = "EQUAL",
                ["value"] = valueNode
            }
        };
    }

    private static Dictionary<string, string> DecodeFields(JsonObject? obj)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (obj is null) return dict;
        foreach (var (key, node) in obj)
        {
            if (node is not JsonObject valObj) continue;
            if (valObj["arrayValue"]?["values"] is JsonArray values)
            {
                var joined = values.Select(PrimitiveValue).Where(v => !string.IsNullOrWhiteSpace(v));
                var arrayText = string.Join(", ", joined);
                if (!string.IsNullOrWhiteSpace(arrayText)) dict[key] = arrayText;
                continue;
            }
            var text = valObj["stringValue"]?.GetValue<string>()
                ?? valObj["integerValue"]?.GetValue<string>()
                ?? valObj["doubleValue"]?.ToJsonString()
                ?? valObj["timestampValue"]?.GetValue<string>()
                ?? (valObj["booleanValue"] is not null ? (valObj["booleanValue"]!.GetValue<bool>() ? "Oui" : "Non") : null);
            if (!string.IsNullOrWhiteSpace(text))
                dict[key] = text;
        }
        return dict;
    }

    private static string? PrimitiveValue(JsonNode? node)
    {
        if (node is not JsonObject value) return null;
        return value["stringValue"]?.GetValue<string>()
            ?? value["integerValue"]?.GetValue<string>()
            ?? value["doubleValue"]?.ToJsonString()
            ?? value["booleanValue"]?.GetValue<bool>().ToString();
    }

    private static CampusRow ToRow(string id, Dictionary<string, string> fields)
    {
        var title = FirstPresent(fields, "title", "name", "courseName", "code", "courseCode", "subject", "displayName", "studentNumber") ?? $"Enregistrement {id}";
        var subtitle = FirstPresent(fields, "description", "day", "date", "startsAt", "facultyId", "programId", "email") ?? string.Empty;
        fields.TryGetValue("status", out var status);
        return new CampusRow(id, title, subtitle, status, fields);
    }

    private static string? FirstPresent(Dictionary<string, string> fields, params string[] keys)
    {
        foreach (var key in keys)
            if (fields.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val))
                return val;
        return null;
    }

    private static string ExtractError(string body)
    {
        try
        {
            var node = JsonNode.Parse(body);
            return node?["error"]?["message"]?.GetValue<string>() ?? body;
        }
        catch { return body; }
    }
}
