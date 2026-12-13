using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using UniFlow.Desktop.Config;
using UniFlow.Desktop.Models;

namespace UniFlow.Desktop.Services;

/// <summary>
/// Client REST Firebase Authentication + lecture/création du profil <c>users/{uid}</c>.
/// Utilise exclusivement le jeton ID utilisateur (aucune clé Admin SDK).
/// </summary>
public sealed class FirebaseAuthService
{
    private const string AuthBase = "https://identitytoolkit.googleapis.com/v1";
    private const string TokenBase = "https://securetoken.googleapis.com/v1";
    private const string FirestoreBase = "https://firestore.googleapis.com/v1";

    private readonly HttpClient _http;
    private string? _idToken;
    private string? _refreshToken;
    private DateTimeOffset _expiresAt = DateTimeOffset.MinValue;

    public CampusUser? CurrentUser { get; private set; }

    public FirebaseAuthService(HttpClient? httpClient = null)
    {
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
    }

    public async Task<CampusUser> LoginAsync(string email, string password, CancellationToken ct = default)
    {
        var apiKey = RequireApiKey();
        var payload = new JsonObject
        {
            ["email"] = email.Trim(),
            ["password"] = password,
            ["returnSecureToken"] = true
        };

        var auth = await PostJsonAsync($"{AuthBase}/accounts:signInWithPassword?key={Uri.EscapeDataString(apiKey)}", payload, null, "Authentification Firebase", ct);
        var token = RequiredString(auth, "idToken");
        var refresh = auth["refreshToken"]?.GetValue<string>();
        var uid = RequiredString(auth, "localId");
        var expiresIn = int.TryParse(auth["expiresIn"]?.GetValue<string>(), out var secs) ? secs : 3600;

        var profileDoc = await GetUserProfileAsync(uid, token, ct);
        var status = ReadField(profileDoc, "status").ToLowerInvariant();
        if (status != "active")
            throw new InvalidOperationException("Ce compte universitaire est en attente de validation ou suspendu. Contactez votre administration.");

        var rawRole = ReadField(profileDoc, "role").ToLowerInvariant();
        if (rawRole is not ("student" or "delegate" or "teacher" or "admin"))
            throw new InvalidOperationException("Le profil ne contient pas un rôle campus valide.");

        var user = new CampusUser(
            Uid: uid,
            Email: FirstNonBlank(ReadField(profileDoc, "email"), email.Trim()),
            DisplayName: FirstNonBlank(ReadField(profileDoc, "displayName"), auth["displayName"]?.GetValue<string>(), email.Trim()),
            FirstName: ReadField(profileDoc, "firstName"),
            LastName: ReadField(profileDoc, "lastName"),
            Role: rawRole,
            Status: status,
            UniversityId: ReadField(profileDoc, "universityId"),
            FacultyId: ReadField(profileDoc, "facultyId"),
            ProgramId: ReadField(profileDoc, "programId"),
            Level: ReadField(profileDoc, "level"),
            StudentNumber: ReadField(profileDoc, "studentNumber"),
            Phone: ReadField(profileDoc, "phone"),
            PhotoUrl: ReadField(profileDoc, "photoUrl"));

        _idToken = token;
        _refreshToken = refresh;
        _expiresAt = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, expiresIn - 120));
        CurrentUser = user;
        return user;
    }

    /// <summary>
    /// Crée un compte étudiant en statut <c>pending</c>. Aucun rôle privilégié n'est accepté.
    /// </summary>
    public async Task<CampusUser> RegisterStudentAsync(
        string fullName, string email, string password,
        string universityId, string facultyId, string programId,
        string level, string studentNumber, CancellationToken ct = default)
    {
        var apiKey = RequireApiKey();
        var payload = new JsonObject
        {
            ["email"] = email.Trim(),
            ["password"] = password,
            ["displayName"] = fullName.Trim(),
            ["returnSecureToken"] = true
        };

        var auth = await PostJsonAsync($"{AuthBase}/accounts:signUp?key={Uri.EscapeDataString(apiKey)}", payload, null, "Création du compte Firebase", ct);
        var uid = RequiredString(auth, "localId");
        var token = RequiredString(auth, "idToken");

        var (firstName, lastName) = SplitName(fullName);
        var now = DateTimeOffset.UtcNow.ToString("O");
        var doc = new JsonObject
        {
            ["fields"] = new JsonObject
            {
                ["uid"] = Str(uid),
                ["email"] = Str(email.Trim()),
                ["displayName"] = Str(fullName.Trim()),
                ["firstName"] = Str(firstName),
                ["lastName"] = Str(lastName),
                ["phone"] = Str(""),
                ["universityId"] = Str(universityId.Trim()),
                ["facultyId"] = Str(facultyId.Trim()),
                ["programId"] = Str(programId.Trim()),
                ["level"] = Str(level.Trim()),
                ["studentNumber"] = Str(studentNumber.Trim()),
                ["role"] = Str("student"),
                ["status"] = Str("pending"),
                ["photoUrl"] = Str(""),
                ["createdAt"] = new JsonObject { ["timestampValue"] = now },
                ["updatedAt"] = new JsonObject { ["timestampValue"] = now }
            }
        };

        var url = $"{FirestoreBase}/projects/{Uri.EscapeDataString(AppConfig.ProjectId)}/databases/(default)/documents/users/{Uri.EscapeDataString(uid)}";
        using var req = new HttpRequestMessage(HttpMethod.Patch, url)
        {
            Content = new StringContent(doc.ToJsonString(), Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        await SendJsonAsync(req, "Création du profil étudiant Firestore", ct);

        // Un profil en attente n'ouvre pas de session applicative active.
        Logout();

        return new CampusUser(uid, email.Trim(), fullName.Trim(), firstName, lastName,
            "student", "pending", universityId.Trim(), facultyId.Trim(), programId.Trim(), level.Trim(), studentNumber.Trim());
    }

    public async Task<string> GetValidIdTokenAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_idToken))
            throw new InvalidOperationException("Session Firebase requise. Reconnectez-vous.");

        if (DateTimeOffset.UtcNow < _expiresAt || string.IsNullOrWhiteSpace(_refreshToken))
            return _idToken;

        var apiKey = RequireApiKey();
        var body = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = _refreshToken
        });

        using var req = new HttpRequestMessage(HttpMethod.Post, $"{TokenBase}/token?key={Uri.EscapeDataString(apiKey)}")
        {
            Content = body
        };
        var refreshed = await SendJsonAsync(req, "Rafraîchissement du jeton Firebase", ct);
        _idToken = RequiredString(refreshed, "id_token");
        _refreshToken = refreshed["refresh_token"]?.GetValue<string>() ?? _refreshToken;
        var expiresIn = int.TryParse(refreshed["expires_in"]?.GetValue<string>(), out var secs) ? secs : 3600;
        _expiresAt = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, expiresIn - 120));
        return _idToken;
    }

    public void Logout()
    {
        _idToken = null;
        _refreshToken = null;
        _expiresAt = DateTimeOffset.MinValue;
        CurrentUser = null;
    }

    private async Task<JsonNode> GetUserProfileAsync(string uid, string token, CancellationToken ct)
    {
        var url = $"{FirestoreBase}/projects/{Uri.EscapeDataString(AppConfig.ProjectId)}/databases/(default)/documents/users/{Uri.EscapeDataString(uid)}";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await SendJsonAsync(req, "Lecture du profil universitaire", ct);
    }

    private Task<JsonNode> PostJsonAsync(string url, JsonNode payload, string? token, string operation, CancellationToken ct)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json")
        };
        if (!string.IsNullOrWhiteSpace(token))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return SendJsonAsync(req, operation, ct);
    }

    private async Task<JsonNode> SendJsonAsync(HttpRequestMessage request, string operation, CancellationToken ct)
    {
        using (request)
        using (var response = await _http.SendAsync(request, ct))
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException(FormatHttpError(operation, (int)response.StatusCode, body));
            return string.IsNullOrWhiteSpace(body) ? new JsonObject() : (JsonNode.Parse(body) ?? new JsonObject());
        }
    }

    private static string RequireApiKey()
    {
        var msg = AppConfig.MissingConfigurationMessage();
        if (msg is not null) throw new InvalidOperationException(msg);
        return AppConfig.ClientApiKey!;
    }

    private static string FormatHttpError(string operation, int code, string body)
    {
        var detail = string.Empty;
        try
        {
            var node = JsonNode.Parse(body);
            detail = node?["error"]?["message"]?.GetValue<string>() ?? string.Empty;
        }
        catch { /* ignore non-JSON body */ }
        if (string.IsNullOrWhiteSpace(detail)) detail = $"HTTP {code}";
        return $"{operation} échouée : {detail} (HTTP {code}). Vérifiez votre configuration et les règles Firebase.";
    }

    private static JsonObject Str(string value) => new() { ["stringValue"] = value };

    private static string ReadField(JsonNode doc, string name)
    {
        var field = doc["fields"]?[name];
        if (field is null) return string.Empty;
        return field["stringValue"]?.GetValue<string>()
            ?? field["integerValue"]?.GetValue<string>()
            ?? (field["booleanValue"]?.GetValue<bool>().ToString() ?? string.Empty);
    }

    private static string RequiredString(JsonNode node, string key)
    {
        var val = node[key]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(val))
            throw new InvalidOperationException($"Réponse Firebase incomplète : champ '{key}' absent.");
        return val;
    }

    private static string FirstNonBlank(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? string.Empty;

    private static (string First, string Last) SplitName(string fullName)
    {
        var parts = fullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => ("", ""),
            1 => (parts[0], ""),
            _ => (parts[0], string.Join(' ', parts.Skip(1)))
        };
    }
}
