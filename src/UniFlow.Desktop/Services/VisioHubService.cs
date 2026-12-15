using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using UniFlow.Desktop.Config;
using UniFlow.Desktop.Models;

namespace UniFlow.Desktop.Services;

/// <summary>
/// Client HTTP REST + WebSocket temps réel pour le service UniFlow Visio Cloud
/// (https://visio.plastitrace.site).
/// </summary>
public sealed class VisioHubService : IDisposable
{
    private readonly HttpClient _http;
    private ClientWebSocket? _ws;
    private CancellationTokenSource? _receiveCts;

    /// <summary>Déclenché à la réception du message welcome avec les pairs et l'historique.</summary>
    public event Action<string, IReadOnlyList<VisioPeerSummary>, IReadOnlyList<VisioChatEntry>>? WelcomeReceived;

    /// <summary>Déclenché lorsqu'un nouveau participant rejoint la salle.</summary>
    public event Action<VisioPeerSummary>? PeerJoined;

    /// <summary>Déclenché lorsqu'un participant quitte la salle.</summary>
    public event Action<string>? PeerLeft;

    /// <summary>Déclenché lors d'un changement d'état micro/caméra/main levée d'un pair.</summary>
    public event Action<string, bool?, bool?, bool?>? PeerStateChanged;

    /// <summary>Déclenché lorsqu'un message de chat arrive dans la salle.</summary>
    public event Action<VisioChatEntry>? ChatReceived;

    /// <summary>Déclenché lors des changements d'état de connexion WebSocket.</summary>
    public event Action<bool, string>? ConnectionStateChanged;

    /// <summary>Identifiant attribué au client Desktop courant par le serveur Visio.</summary>
    public string? CurrentPeerId { get; private set; }

    public VisioHubService(HttpClient? httpClient = null)
    {
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
    }

    /// <summary>Normalise un identifiant de salle Visio compatible URL et WebSocket.</summary>
    public static string NormalizeRoomId(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "UNIFLOW-AMPHI";
        var sb = new StringBuilder(raw.Length);
        var lastDash = false;
        foreach (var ch in raw.Trim())
        {
            if (char.IsLetterOrDigit(ch) || ch == '_' || ch == '-')
            {
                sb.Append(ch);
                lastDash = false;
            }
            else if (!lastDash && sb.Length > 0)
            {
                sb.Append('-');
                lastDash = true;
            }
            if (sb.Length >= 64) break;
        }
        var result = sb.ToString().Trim('-');
        return string.IsNullOrWhiteSpace(result) ? "UNIFLOW-AMPHI" : result;
    }

    /// <summary>Construit l'URL HTTPS directe vers la salle vidéo WebRTC HD.</summary>
    public static string BuildDirectVideoUrl(string? roomId, string? baseHttpUrl = null)
    {
        var baseUrl = (string.IsNullOrWhiteSpace(baseHttpUrl) ? AppConfig.VisioCloudHttpUrl : baseHttpUrl).TrimEnd('/');
        return $"{baseUrl}/visio?room={Uri.EscapeDataString(NormalizeRoomId(roomId))}";
    }

    /// <summary>Construit l'URL vers le portail invité UniFlow Web.</summary>
    public static string BuildWebPortalUrl(string? roomId, string? basePortalUrl = null)
    {
        var baseUrl = (string.IsNullOrWhiteSpace(basePortalUrl) ? AppConfig.DefaultVisioWebPortalUrl : basePortalUrl).TrimEnd('/');
        return $"{baseUrl}/#/visio?room={Uri.EscapeDataString(NormalizeRoomId(roomId))}";
    }

    /// <summary>Construit l'URL WebSocket sécurisée WSS pour signalisation et chat.</summary>
    public static string BuildWebSocketUrl(string? roomId, string? baseWsUrl = null)
    {
        var baseUrl = (string.IsNullOrWhiteSpace(baseWsUrl) ? AppConfig.VisioCloudWsUrl : baseWsUrl).TrimEnd('/');
        return $"{baseUrl}?room={Uri.EscapeDataString(NormalizeRoomId(roomId))}";
    }

    /// <summary>Récupère la liste des salles actives et programmées depuis /api/rooms.</summary>
    public async Task<IReadOnlyList<VisioRoomSummary>> ListRoomsAsync(CancellationToken ct = default)
    {
        var response = await _http.GetAsync($"{AppConfig.VisioCloudHttpUrl}/api/rooms", ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return ParseRoomsJson(json);
    }

    /// <summary>Crée ou met à jour une salle Visio sur le serveur Cloud via POST /api/rooms.</summary>
    public async Task<VisioRoomSummary?> CreateRoomAsync(
        string? roomId,
        string title,
        string hostName,
        string courseCode,
        CancellationToken ct = default)
    {
        var payload = new Dictionary<string, string>
        {
            ["roomId"] = NormalizeRoomId(roomId ?? courseCode),
            ["title"] = string.IsNullOrWhiteSpace(title) ? $"Salle {courseCode}" : title.Trim(),
            ["courseCode"] = string.IsNullOrWhiteSpace(courseCode) ? "UY1-LIVE" : courseCode.Trim(),
            ["hostName"] = string.IsNullOrWhiteSpace(hostName) ? "Campus UY1" : hostName.Trim(),
        };
        var response = await _http.PostAsJsonAsync($"{AppConfig.VisioCloudHttpUrl}/api/rooms", payload, ct)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return ParseCreatedRoomJson(json);
    }

    /// <summary>Établit la connexion WebSocket temps réel sur une salle Visio Cloud.</summary>
    public async Task ConnectRoomAsync(string roomId, string displayName, string role, CancellationToken ct = default)
    {
        await DisconnectAsync().ConfigureAwait(false);

        var normalized = NormalizeRoomId(roomId);
        var wsUri = new Uri(BuildWebSocketUrl(normalized));
        var socket = new ClientWebSocket();
        _ws = socket;
        _receiveCts = CancellationTokenSource.CreateLinkedTokenSource(ct);

        ConnectionStateChanged?.Invoke(false, $"Connexion à {normalized}…");
        await socket.ConnectAsync(wsUri, _receiveCts.Token).ConfigureAwait(false);

        var joinPayload = JsonSerializer.Serialize(new
        {
            type = "join",
            roomId = normalized,
            name = string.IsNullOrWhiteSpace(displayName) ? "Desktop UY1" : displayName.Trim(),
            role = string.IsNullOrWhiteSpace(role) ? "student" : role.Trim(),
            micOn = false,
            camOn = false,
            platform = "desktop-avalonia",
        });
        await SendRawJsonAsync(socket, joinPayload, _receiveCts.Token).ConfigureAwait(false);
        ConnectionStateChanged?.Invoke(true, $"Connecté · Salle {normalized} (visio.plastitrace.site)");

        _ = Task.Run(() => ReceiveLoopAsync(socket, _receiveCts.Token), CancellationToken.None);
    }

    /// <summary>Envoie un message texte dans la discussion de la salle active.</summary>
    public async Task SendChatAsync(string text, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text) || _ws is not { State: WebSocketState.Open }) return;
        var payload = JsonSerializer.Serialize(new
        {
            type = "chat",
            text = text.Trim(),
        });
        await SendRawJsonAsync(_ws, payload, ct).ConfigureAwait(false);
    }

    /// <summary>Ferme proprement la connexion WebSocket active.</summary>
    public async Task DisconnectAsync()
    {
        try
        {
            _receiveCts?.Cancel();
            if (_ws is { State: WebSocketState.Open or WebSocketState.CloseReceived })
            {
                await _ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "Client disconnect", CancellationToken.None)
                    .ConfigureAwait(false);
            }
        }
        catch
        {
            // Fermeture best-effort
        }
        finally
        {
            _ws?.Dispose();
            _ws = null;
            _receiveCts?.Dispose();
            _receiveCts = null;
            CurrentPeerId = null;
            ConnectionStateChanged?.Invoke(false, "Déconnecté · Cloud visio.plastitrace.site");
        }
    }

    /// <summary>Parse la réponse JSON de GET /api/rooms.</summary>
    public static IReadOnlyList<VisioRoomSummary> ParseRoomsJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("rooms", out var roomsProp) || roomsProp.ValueKind != JsonValueKind.Array)
            return [];

        var list = new List<VisioRoomSummary>();
        foreach (var item in roomsProp.EnumerateArray())
        {
            var parsed = ParseRoomElement(item);
            if (parsed is not null) list.Add(parsed);
        }
        return list;
    }

    /// <summary>Parse la réponse JSON de POST /api/rooms.</summary>
    public static VisioRoomSummary? ParseCreatedRoomJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("room", out var roomProp) || roomProp.ValueKind != JsonValueKind.Object)
            return null;
        return ParseRoomElement(roomProp);
    }

    private static VisioRoomSummary? ParseRoomElement(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Object) return null;
        var id = GetString(el, "id");
        if (string.IsNullOrWhiteSpace(id)) return null;
        return new VisioRoomSummary(
            Id: id,
            Title: GetString(el, "title", $"Salle {id}"),
            CourseCode: GetString(el, "courseCode", id),
            HostName: GetString(el, "hostName", "Campus UY1"),
            Filiere: GetString(el, "filiere", "Campus UY1"),
            Niveau: GetString(el, "niveau", "Tous"),
            ParticipantCount: el.TryGetProperty("participantCount", out var pc) && pc.TryGetInt32(out var count) ? count : 0,
            IsLive: el.TryGetProperty("isLive", out var live) && live.ValueKind == JsonValueKind.True,
            JoinUrl: GetString(el, "joinUrl", BuildDirectVideoUrl(id)),
            WebUrl: GetString(el, "webUrl", BuildWebPortalUrl(id)),
            WsUrl: GetString(el, "wsUrl", BuildWebSocketUrl(id)));
    }

    private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken ct)
    {
        var buffer = new byte[16 * 1024];
        using var ms = new MemoryStream();
        try
        {
            while (!ct.IsCancellationRequested && socket.State == WebSocketState.Open)
            {
                ms.SetLength(0);
                WebSocketReceiveResult result;
                do
                {
                    result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), ct).ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close) return;
                    ms.Write(buffer, 0, result.Count);
                }
                while (!result.EndOfMessage);

                if (result.MessageType != WebSocketMessageType.Text) continue;
                var text = Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
                ProcessIncomingJson(text);
            }
        }
        catch (OperationCanceledException)
        {
            // Arrêt attendu
        }
        catch
        {
            ConnectionStateChanged?.Invoke(false, "Connexion Visio interrompue");
        }
    }

    private void ProcessIncomingJson(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var type = GetString(root, "type");
            if (type == "welcome")
            {
                var myId = GetString(root, "peerId");
                CurrentPeerId = myId;
                var peers = new List<VisioPeerSummary>();
                if (root.TryGetProperty("peers", out var peersArr) && peersArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var p in peersArr.EnumerateArray())
                    {
                        var mapped = ParsePeerElement(p);
                        if (mapped is not null) peers.Add(mapped);
                    }
                }
                var messages = new List<VisioChatEntry>();
                if (root.TryGetProperty("messages", out var msgsArr) && msgsArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var m in msgsArr.EnumerateArray())
                    {
                        var mapped = ParseChatElement(m);
                        if (mapped is not null) messages.Add(mapped);
                    }
                }
                WelcomeReceived?.Invoke(myId, peers, messages);
            }
            else if (type == "peer-joined" && root.TryGetProperty("peer", out var peerEl))
            {
                var mapped = ParsePeerElement(peerEl);
                if (mapped is not null) PeerJoined?.Invoke(mapped);
            }
            else if (type == "peer-left")
            {
                var peerId = GetString(root, "peerId");
                if (!string.IsNullOrWhiteSpace(peerId)) PeerLeft?.Invoke(peerId);
            }
            else if (type == "state-change")
            {
                var peerId = GetString(root, "peerId");
                if (!string.IsNullOrWhiteSpace(peerId))
                {
                    PeerStateChanged?.Invoke(
                        peerId,
                        GetNullableBool(root, "micOn"),
                        GetNullableBool(root, "camOn"),
                        GetNullableBool(root, "handRaised"));
                }
            }
            else if (type == "chat" && root.TryGetProperty("message", out var chatEl))
            {
                var mapped = ParseChatElement(chatEl);
                if (mapped is not null) ChatReceived?.Invoke(mapped);
            }
        }
        catch
        {
            // Ignorer les trames malformées
        }
    }

    private static VisioPeerSummary? ParsePeerElement(JsonElement p)
    {
        if (p.ValueKind != JsonValueKind.Object) return null;
        var id = GetString(p, "id");
        if (string.IsNullOrWhiteSpace(id)) return null;
        return new VisioPeerSummary(
            Id: id,
            Name: GetString(p, "name", "Participant UY1"),
            Role: GetString(p, "role", "student"),
            MicOn: !p.TryGetProperty("micOn", out var mic) || mic.ValueKind != JsonValueKind.False,
            CamOn: p.TryGetProperty("camOn", out var cam) && cam.ValueKind == JsonValueKind.True,
            HandRaised: p.TryGetProperty("handRaised", out var hand) && hand.ValueKind == JsonValueKind.True,
            Platform: GetString(p, "platform", "cloud"));
    }

    private static VisioChatEntry? ParseChatElement(JsonElement m)
    {
        if (m.ValueKind != JsonValueKind.Object) return null;
        var id = GetString(m, "id");
        var text = GetString(m, "text");
        if (string.IsNullOrWhiteSpace(text)) return null;
        return new VisioChatEntry(
            Id: string.IsNullOrWhiteSpace(id) ? Guid.NewGuid().ToString("N") : id,
            SenderId: GetString(m, "senderId"),
            SenderName: GetString(m, "senderName", "Participant UY1"),
            SenderRole: GetString(m, "senderRole", "campus"),
            Text: text,
            Time: GetString(m, "time"));
    }

    private static string GetString(JsonElement el, string prop, string fallback = "") =>
        el.TryGetProperty(prop, out var val) && val.ValueKind == JsonValueKind.String
            ? val.GetString() ?? fallback
            : fallback;

    private static bool? GetNullableBool(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var val) && (val.ValueKind == JsonValueKind.True || val.ValueKind == JsonValueKind.False)
            ? val.GetBoolean()
            : null;

    private static Task SendRawJsonAsync(ClientWebSocket socket, string json, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        return socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, ct);
    }

    public void Dispose()
    {
        _receiveCts?.Cancel();
        _ws?.Dispose();
        _receiveCts?.Dispose();
    }
}
