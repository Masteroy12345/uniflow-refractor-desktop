namespace UniFlow.Desktop.Models;

/// <summary>Représente une salle de visioconférence publiée par le service Cloud.</summary>
public sealed record VisioRoomSummary(
    string Id,
    string Title,
    string CourseCode,
    string HostName,
    string Filiere,
    string Niveau,
    int ParticipantCount,
    bool IsLive,
    string JoinUrl,
    string WebUrl,
    string WsUrl)
{
    public string Subtitle => $"{CourseCode} · {HostName} · {ParticipantCount} en ligne";
    public string StatusLabel => IsLive ? "En direct" : "Prête";
}

/// <summary>Représente un participant connecté à un salon Visio en temps réel.</summary>
public sealed record VisioPeerSummary(
    string Id,
    string Name,
    string Role,
    bool MicOn,
    bool CamOn,
    bool HandRaised,
    string Platform)
{
    public string MediaBadge => $"{(MicOn ? "Micro ON" : "Muet")} · {(CamOn ? "Cam ON" : "Cam OFF")}{(HandRaised ? " · Main levée" : string.Empty)}";
}

/// <summary>Message de discussion en direct dans une salle Visio.</summary>
public sealed record VisioChatEntry(
    string Id,
    string SenderId,
    string SenderName,
    string SenderRole,
    string Text,
    string Time);
