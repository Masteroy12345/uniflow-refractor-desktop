namespace UniFlow.Desktop.Config;

public static class AppConfig
{
    public const string AppName = "UniFlow Desktop";
    public const string AppVersion = "3.0.0";
    public const string OrgName = "KERNEL FORGE";

    // Configuration client publique Firebase (aucune clé Admin SDK ni secret privilégié).
    public const string DefaultFirebaseProjectId = "uniflow-d79e0";
    public const string FirebaseApiKeyEnv = "UNIFLOW_FIREBASE_API_KEY";
    public const string FirebaseProjectIdEnv = "UNIFLOW_FIREBASE_PROJECT_ID";
    public const string GoogleOAuthClientIdEnv = "UNIFLOW_GOOGLE_CLIENT_ID";
    public const string GoogleOAuthClientSecretEnv = "UNIFLOW_GOOGLE_CLIENT_SECRET";

    // Identité Microsoft Store enregistrée — ne pas renommer ni réidentifier.
    public const string StorePackageName = "KERNELFORGE.Uniflowwork";
    public const string StorePublisher = "CN=200A91F7-4B15-441F-9332-83F216885B09";
    public const string StorePublisherDisplayName = "KERNEL FORGE";
    public const string StorePackageFamilyName = "KERNELFORGE.Uniflowwork_3wyzhk1x8xr0a";
    public const string StoreId = "9NGZKFGK98K6";

    // Service UniFlow Visio Cloud (WebRTC + Signalisation WSS)
    public const string VisioCloudHttpUrlEnv = "UNIFLOW_VISIO_HTTP_URL";
    public const string VisioCloudWsUrlEnv = "UNIFLOW_VISIO_WS_URL";
    public const string DefaultVisioCloudHttpUrl = "https://visio.plastitrace.site";
    public const string DefaultVisioCloudWsUrl = "wss://visio.plastitrace.site/ws";
    public const string DefaultVisioWebPortalUrl = "https://uniflow-web-test.vercel.app";

    public static string VisioCloudHttpUrl =>
        (FirstNonBlank(
            Environment.GetEnvironmentVariable(VisioCloudHttpUrlEnv),
            Environment.GetEnvironmentVariable("VITE_VISIO_HTTP_URL")) ?? DefaultVisioCloudHttpUrl).TrimEnd('/');

    public static string VisioCloudWsUrl =>
        (FirstNonBlank(
            Environment.GetEnvironmentVariable(VisioCloudWsUrlEnv),
            Environment.GetEnvironmentVariable("VITE_VISIO_WS_URL")) ?? DefaultVisioCloudWsUrl).TrimEnd('/');

    public static string ProjectId =>
        FirstNonBlank(Environment.GetEnvironmentVariable(FirebaseProjectIdEnv)) ?? DefaultFirebaseProjectId;

    public static string? ClientApiKey =>
        FirstNonBlank(
            Environment.GetEnvironmentVariable(FirebaseApiKeyEnv),
            Environment.GetEnvironmentVariable("VITE_FIREBASE_API_KEY"));

    public static string? GoogleOAuthClientId =>
        FirstNonBlank(Environment.GetEnvironmentVariable(GoogleOAuthClientIdEnv));

    public static string? GoogleOAuthClientSecret =>
        FirstNonBlank(Environment.GetEnvironmentVariable(GoogleOAuthClientSecretEnv));

    public static string? MissingConfigurationMessage() =>
        ClientApiKey is null
            ? $"Configuration Firebase manquante : définissez {FirebaseApiKeyEnv} (clé API client publique Firebase, jamais une clé Admin SDK)."
            : null;

    private static string? FirstNonBlank(params string?[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
                return value.Trim();
        }
        return null;
    }
}
