# UniFlow Desktop — C# (.NET 8 / Avalonia UI 11)

Client desktop multiplateforme (Windows, Linux, macOS) écrit en **C# / .NET 8** avec **Avalonia UI 11** et **CommunityToolkit.Mvvm**. L’application s’authentifie via Firebase Authentication REST (email/mot de passe + rafraîchissement automatique du jeton ID) et interroge Cloud Firestore REST avec le jeton de l’utilisateur connecté. Aucune clé Admin SDK ni donnée fictive n’est embarquée.

## Configuration Firebase

- Projet par défaut : `uniflow-d79e0` (surchargeable via `UNIFLOW_FIREBASE_PROJECT_ID`).
- Clé API client publique : fournie à l’exécution via `UNIFLOW_FIREBASE_API_KEY` (voir `.env.example`).

## Contrat Firestore & sécurité

Les 14 collections du contrat campus (`academic_courses`, `academic_schedules`, `academic_enrollments`, `academic_assignments`, `academic_submissions`, `academic_grades`, `attendance_sessions`, `attendance_records`, `classrooms`, `notifications`, `academic_library`, `tuition_payments`, `scholarships`, `users`) sont interrogées exclusivement par `documents:runQuery` (limite 100) avec les filtres exigés par `firestore.rules`.

L’identité Microsoft Store enregistrée est conservée à l’identique :
- Package Name : `KERNELFORGE.Uniflowwork`
- Publisher : `CN=200A91F7-4B15-441F-9332-83F216885B09`
- Publisher Display Name : `KERNEL FORGE`
- PFN : `KERNELFORGE.Uniflowwork_3wyzhk1x8xr0a`
- Store ID : `9NGZKFGK98K6`

## Build & tests (sur serveur / CI)

```bash
dotnet restore UniFlow.Desktop.sln
dotnet test UniFlow.Desktop.sln
dotnet build src/UniFlow.Desktop/UniFlow.Desktop.csproj -c Release
```
