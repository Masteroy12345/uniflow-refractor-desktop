using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UniFlow.Desktop.Config;
using UniFlow.Desktop.Models;
using UniFlow.Desktop.Services;

namespace UniFlow.Desktop.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    private readonly FirebaseAuthService _auth;
    private readonly CampusFirestoreService _firestore;
    private readonly List<CampusRow> _allRows = [];

    [ObservableProperty] private bool _isAuthenticated;
    [ObservableProperty] private bool _isRegisterMode;
    [ObservableProperty] private bool _isCompletingGoogleProfile;
    [ObservableProperty] private bool _isBusy;
    private PendingGoogleIdentity? _pendingGoogleIdentity;
    [ObservableProperty] private string _email = string.Empty;
    [ObservableProperty] private string _password = string.Empty;
    [ObservableProperty] private string _fullName = string.Empty;
    [ObservableProperty] private string _universityId = Uy1Catalog.Universities[0].Id;
    [ObservableProperty] private string _facultyId = Uy1Catalog.Universities[0].Faculties[0].Id;
    [ObservableProperty] private string _programId = Uy1Catalog.Universities[0].Faculties[0].Programs[0].Id;
    [ObservableProperty] private string _level = Uy1Catalog.Universities[0].Faculties[0].Programs[0].Levels[0];
    [ObservableProperty] private string _studentNumber = string.Empty;

    [ObservableProperty] private Uy1UniversityOption _selectedUniversity = Uy1Catalog.Universities[0];
    [ObservableProperty] private Uy1FacultyOption _selectedFaculty = Uy1Catalog.Universities[0].Faculties[0];
    [ObservableProperty] private Uy1ProgramOption _selectedProgram = Uy1Catalog.Universities[0].Faculties[0].Programs[0];

    public IReadOnlyList<Uy1UniversityOption> AvailableUniversities => Uy1Catalog.Universities;
    public IReadOnlyList<Uy1FacultyOption> AvailableFaculties => SelectedUniversity.Faculties;
    public IReadOnlyList<Uy1ProgramOption> AvailablePrograms => SelectedFaculty.Programs;
    public IReadOnlyList<string> AvailableLevels => SelectedProgram.Levels;

    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private string? _statusMessage;
    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private bool _isDarkTheme;
    [ObservableProperty] private CampusUser? _currentUser;
    [ObservableProperty] private CampusModuleItem? _selectedModule;
    [ObservableProperty] private string _viewMode = "cards";
    [ObservableProperty] private string? _selectedFacultyFilter;
    [ObservableProperty] private string? _selectedProgramFilter;
    [ObservableProperty] private string? _selectedLevelFilter;
    [ObservableProperty] private string? _selectedTypeFilter;
    [ObservableProperty] private string? _selectedCategoryFilter;
    [ObservableProperty] private CampusSortOption? _selectedSortOption;
    [ObservableProperty] private bool _isSortDescending;
    public ObservableCollection<string> FacultyFilters { get; } = [];
    public ObservableCollection<string> ProgramFilters { get; } = [];
    public ObservableCollection<string> LevelFilters { get; } = [];
    public ObservableCollection<string> TypeFilters { get; } = [];
    public ObservableCollection<string> CategoryFilters { get; } = [];
    public ObservableCollection<TimetableSlotRow> ScheduleMatrixRows { get; } = [];
    public IReadOnlyList<CampusSortOption> SortOptions { get; } = new[] { new CampusSortOption("default", "Par défaut"), new("schedule", "Horaire"), new("title", "Intitulé"), new("code", "Code"), new("classroom", "Salle"), new("capacity", "Capacité"), new("level", "Niveau"), new("status", "Statut") };
    public bool IsMatrixView => ViewMode == "matrix";
    public bool IsTableView => ViewMode == "table";
    public bool IsCardsView => ViewMode == "cards";
    public bool CanShowMatrixView => SelectedModule?.Collection == "academic_schedules";
    public bool HasFacultyFilter => FacultyFilters.Count > 1;
    public bool HasProgramFilter => ProgramFilters.Count > 1;
    public bool HasLevelFilter => LevelFilters.Count > 1;
    public bool HasTypeFilter => TypeFilters.Count > 1;
    public bool HasCategoryFilter => CategoryFilters.Count > 1;
    public bool HasAnyActiveFilter => new[] { SelectedFacultyFilter, SelectedProgramFilter, SelectedLevelFilter, SelectedTypeFilter, SelectedCategoryFilter }.Any(v => !string.IsNullOrEmpty(v));
    public bool IsMatrixViewVisible => IsMatrixView && !IsBusy && !HasError && Rows.Count > 0;
    public bool IsTableViewVisible => IsTableView && !IsBusy && !HasError && Rows.Count > 0;
    public bool IsCardsViewVisible => IsCardsView && !IsBusy && !HasError && Rows.Count > 0;
    public string SortDirectionLabel => IsSortDescending ? "↓ Décroissant" : "↑ Croissant";
    public string ScheduleSummaryText { get; private set; } = "0 séances · 0 UE · 0 salles";

    public string ProjectBadge => $"Firebase · {AppConfig.ProjectId}";
    public string? ConfigWarning => AppConfig.MissingConfigurationMessage();
    public bool HasConfigWarning => ConfigWarning is not null;
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);
    public bool HasSearchQuery => !string.IsNullOrWhiteSpace(SearchQuery);
    public bool IsStandardAuthForm => !IsCompletingGoogleProfile;
    public string PendingGoogleEmail => _pendingGoogleIdentity?.Email ?? string.Empty;
    public bool IsEmpty => !IsBusy && Rows.Count == 0 && !HasError;
    public bool HasNoSearchResults => !IsBusy && !HasError && (HasSearchQuery || HasAnyActiveFilter) && _allRows.Count > 0 && Rows.Count == 0;
    public bool HasNoDocuments => IsEmpty && !HasSearchQuery && !HasAnyActiveFilter;
    public string ThemeToggleLabel => IsDarkTheme ? "Mode clair" : "Mode sombre";
    public string ResultsSummary =>
        HasSearchQuery || HasAnyActiveFilter
            ? $"{Rows.Count} / {_allRows.Count} documents"
            : _allRows.Count == 0
                ? "0 document"
                : $"{Rows.Count} document{(Rows.Count > 1 ? "s" : "")}";

    public ObservableCollection<CampusModuleItem> Modules { get; } = [];
    public ObservableCollection<CampusRow> Rows { get; } = [];

    public MainWindowViewModel(FirebaseAuthService auth, CampusFirestoreService firestore)
    {
        _auth = auth;
        _firestore = firestore;
    }

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(IsEmpty));
        NotifyResultState();
    }

    partial void OnStatusMessageChanged(string? value) => OnPropertyChanged(nameof(HasStatus));
    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsEmpty));
        NotifyResultState();
    }
    partial void OnIsCompletingGoogleProfileChanged(bool value)
    {
        OnPropertyChanged(nameof(IsStandardAuthForm));
        OnPropertyChanged(nameof(PendingGoogleEmail));
    }

    partial void OnSelectedUniversityChanged(Uy1UniversityOption value)
    {
        if (value is null) return;
        UniversityId = value.Id;
        OnPropertyChanged(nameof(AvailableFaculties));
        SelectedFaculty = value.Faculties[0];
    }

    partial void OnSelectedFacultyChanged(Uy1FacultyOption value)
    {
        if (value is null) return;
        FacultyId = value.Id;
        OnPropertyChanged(nameof(AvailablePrograms));
        SelectedProgram = value.Programs[0];
    }

    partial void OnSelectedProgramChanged(Uy1ProgramOption value)
    {
        if (value is null) return;
        ProgramId = value.Id;
        OnPropertyChanged(nameof(AvailableLevels));
        Level = value.Levels[0];
    }

    partial void OnSearchQueryChanged(string value)
    {
        OnPropertyChanged(nameof(HasSearchQuery));
        ApplyFilter();
        NotifyResultState();
    }

    partial void OnViewModeChanged(string value) { OnPropertyChanged(nameof(IsMatrixView)); OnPropertyChanged(nameof(IsTableView)); OnPropertyChanged(nameof(IsCardsView)); NotifyResultState(); }
    partial void OnIsSortDescendingChanged(bool value) { OnPropertyChanged(nameof(SortDirectionLabel)); ApplyFilter(); }
    partial void OnSelectedSortOptionChanged(CampusSortOption? value) => ApplyFilter();
    partial void OnSelectedFacultyFilterChanged(string? value) { RebuildDependentFilters(); ApplyFilter(); NotifyResultState(); }
    partial void OnSelectedProgramFilterChanged(string? value) { RebuildLevelFilters(); ApplyFilter(); NotifyResultState(); }
    partial void OnSelectedLevelFilterChanged(string? value) { ApplyFilter(); NotifyResultState(); }
    partial void OnSelectedTypeFilterChanged(string? value) { ApplyFilter(); NotifyResultState(); }
    partial void OnSelectedCategoryFilterChanged(string? value) { ApplyFilter(); NotifyResultState(); }

    partial void OnIsDarkThemeChanged(bool value)
    {
        OnPropertyChanged(nameof(ThemeToggleLabel));
        if (Application.Current is not null)
        {
            Application.Current.RequestedThemeVariant = value ? ThemeVariant.Dark : ThemeVariant.Light;
        }
    }

    [RelayCommand]
    private void ToggleTheme() => IsDarkTheme = !IsDarkTheme;

    [RelayCommand]
    private void ClearSearch() => SearchQuery = string.Empty;

    partial void OnSelectedModuleChanged(CampusModuleItem? value)
    {
        SelectedFacultyFilter = SelectedProgramFilter = SelectedLevelFilter = SelectedTypeFilter = SelectedCategoryFilter = null;
        _allRows.Clear();
        Rows.Clear();
        ScheduleMatrixRows.Clear();
        RebuildDependentFilters();
        IsSortDescending = false;
        ViewMode = value?.Collection switch { "academic_schedules" => "matrix", "academic_courses" or "classrooms" => "table", _ => "cards" };
        SelectedSortOption = SortOptions.FirstOrDefault(o => o.Key == (value?.Collection == "academic_schedules" ? "schedule" : value?.Collection == "classrooms" ? "capacity" : "default"));
        OnPropertyChanged(nameof(CanShowMatrixView));
        NotifyResultState();
        if (value is not null && IsAuthenticated)
            _ = LoadSelectedModuleAsync();
    }

    [RelayCommand] private void SetViewMode(string mode) { if (mode is "matrix" or "table" or "cards") ViewMode = mode; }
    [RelayCommand] private void ToggleSortDirection() => IsSortDescending = !IsSortDescending;
    [RelayCommand] private void ResetFilters() { SelectedFacultyFilter = SelectedProgramFilter = SelectedLevelFilter = SelectedTypeFilter = SelectedCategoryFilter = null; }
    [RelayCommand] private void ClearAllFilters() { SearchQuery = string.Empty; ResetFilters(); }

    private void RebuildDependentFilters()
    {
        var collection = SelectedModule?.Collection;
        var supportsCampusFilters = collection is "academic_schedules" or "academic_courses" or "classrooms";
        FillOptions(FacultyFilters, supportsCampusFilters ? _allRows.Select(r => r.FacultyCodeDisplay) : []);
        var candidates = _allRows.Where(r => string.IsNullOrEmpty(SelectedFacultyFilter) || r.FacultyCodeDisplay.Equals(SelectedFacultyFilter, StringComparison.OrdinalIgnoreCase));
        FillOptions(ProgramFilters, supportsCampusFilters ? candidates.Select(r => r.FieldValue("programId")) : []);
        if (SelectedProgramFilter is not null && !ProgramFilters.Contains(SelectedProgramFilter)) SelectedProgramFilter = null;
        RebuildLevelFilters(); OnPropertyChanged(nameof(HasFacultyFilter)); OnPropertyChanged(nameof(HasProgramFilter));
    }
    private void RebuildLevelFilters()
    {
        var collection = SelectedModule?.Collection;
        var supportsCampusFilters = collection is "academic_schedules" or "academic_courses" or "classrooms";
        var candidates = _allRows.Where(r => (string.IsNullOrEmpty(SelectedFacultyFilter) || r.FacultyCodeDisplay.Equals(SelectedFacultyFilter, StringComparison.OrdinalIgnoreCase)) && (string.IsNullOrEmpty(SelectedProgramFilter) || r.FieldValue("programId").Equals(SelectedProgramFilter, StringComparison.OrdinalIgnoreCase)));
        FillLevelOptions(LevelFilters, supportsCampusFilters ? candidates.Select(r => r.FieldValue("level")) : []);
        FillOptions(TypeFilters, collection == "academic_schedules" ? _allRows.Select(r => r.SessionType) : []);
        FillOptions(CategoryFilters, collection == "classrooms" ? _allRows.Select(r => r.KindDisplay) : []);
        OnPropertyChanged(nameof(HasLevelFilter)); OnPropertyChanged(nameof(HasTypeFilter)); OnPropertyChanged(nameof(HasCategoryFilter));
        OnPropertyChanged(nameof(HasFacultyFilter)); OnPropertyChanged(nameof(HasProgramFilter));
    }
    private static void FillOptions(ObservableCollection<string> target, IEnumerable<string> values) { target.Clear(); foreach (var value in values.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(v => v, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("fr-FR"), true))) target.Add(value); }
    private static void FillLevelOptions(ObservableCollection<string> target, IEnumerable<string> values)
    {
        var ranks = new[] { "L1", "L2", "L3", "M1", "M2", "D1", "D2", "D3" };
        target.Clear();
        foreach (var value in values.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.OrdinalIgnoreCase)
                     .OrderBy(v => Array.IndexOf(ranks, v.Trim().ToUpperInvariant()) is var rank && rank >= 0 ? rank : int.MaxValue)
                     .ThenBy(v => v, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("fr-FR"), true))) target.Add(value);
    }

    private void NotifyResultState()
    {
        OnPropertyChanged(nameof(HasAnyActiveFilter));
        OnPropertyChanged(nameof(HasNoSearchResults));
        OnPropertyChanged(nameof(HasNoDocuments));
        OnPropertyChanged(nameof(ResultsSummary));
        OnPropertyChanged(nameof(IsMatrixViewVisible));
        OnPropertyChanged(nameof(IsTableViewVisible));
        OnPropertyChanged(nameof(IsCardsViewVisible));
    }

    [RelayCommand]
    private void ToggleAuthMode()
    {
        ErrorMessage = null;
        StatusMessage = null;
        IsRegisterMode = !IsRegisterMode;
    }

    [RelayCommand]
    private async Task LoginAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;
        if (!IsValidEmail(Email) || string.IsNullOrWhiteSpace(Password))
        {
            ErrorMessage = "Saisissez une adresse e-mail valide et votre mot de passe.";
            return;
        }

        IsBusy = true;
        try
        {
            var user = await _auth.LoginAsync(Email.Trim(), Password);
            CurrentUser = user;
            IsAuthenticated = true;
            Password = string.Empty;
            BuildModulesForUser(user);
            SelectedModule = Modules.FirstOrDefault();
        }
        catch (Exception ex)
        {
            ErrorMessage = FriendlyError(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task LoginWithGoogleAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;
        IsBusy = true;
        try
        {
            var result = await _auth.LoginWithGoogleAsync();
            if (result.User is not null)
            {
                CurrentUser = result.User;
                IsAuthenticated = true;
                BuildModulesForUser(result.User);
                SelectedModule = Modules.FirstOrDefault();
                return;
            }
            if (result.PendingIdentity is not null)
            {
                _pendingGoogleIdentity = result.PendingIdentity;
                FullName = result.PendingIdentity.DisplayName;
                Email = result.PendingIdentity.Email;
                IsCompletingGoogleProfile = true;
                StatusMessage = "Compte Google vérifié. Complétez vos informations universitaires pour finaliser votre profil.";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = FriendlyError(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task CompleteGoogleProfileAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;
        if (_pendingGoogleIdentity is null)
        {
            IsCompletingGoogleProfile = false;
            ErrorMessage = "Session Google introuvable. Reconnectez-vous avec Google.";
            return;
        }
        if (!IsValidStudentProfile())
        {
            ErrorMessage = "Complétez tous les champs institutionnels et votre matricule étudiant.";
            return;
        }

        IsBusy = true;
        try
        {
            var user = await _auth.CompleteGoogleStudentProfileAsync(
                _pendingGoogleIdentity, FullName, UniversityId, FacultyId, ProgramId, Level, StudentNumber);
            _pendingGoogleIdentity = null;
            IsCompletingGoogleProfile = false;
            IsRegisterMode = false;
            Password = string.Empty;
            CurrentUser = user;
            IsAuthenticated = true;
            BuildModulesForUser(user);
            SelectedModule = Modules.FirstOrDefault();
            StatusMessage = "Profil campus activé via Google.";
        }
        catch (Exception ex)
        {
            ErrorMessage = FriendlyError(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void CancelGoogleProfile()
    {
        _pendingGoogleIdentity = null;
        IsCompletingGoogleProfile = false;
        ErrorMessage = null;
        StatusMessage = null;
    }

    [RelayCommand]
    private async Task RegisterAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;
        if (!IsValidEmail(Email) || string.IsNullOrWhiteSpace(FullName) || Password.Length < 8 || !IsValidStudentProfile())
        {
            ErrorMessage = "Vérifiez votre e-mail, votre nom, votre cursus, votre matricule et le mot de passe (8 caractères minimum).";
            return;
        }

        IsBusy = true;
        try
        {
            var user = await _auth.RegisterStudentAsync(FullName.Trim(), Email.Trim(), Password, UniversityId, FacultyId, ProgramId, Level, StudentNumber.Trim());
            Password = string.Empty;
            IsRegisterMode = false;
            CurrentUser = user;
            IsAuthenticated = true;
            BuildModulesForUser(user);
            SelectedModule = Modules.FirstOrDefault();
            StatusMessage = "Compte étudiant créé et activé.";
        }
        catch (Exception ex)
        {
            ErrorMessage = FriendlyError(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RefreshAsync() => await LoadSelectedModuleAsync();

    [RelayCommand]
    private void Logout()
    {
        _auth.Logout();
        CurrentUser = null;
        IsAuthenticated = false;
        Modules.Clear();
        _allRows.Clear();
        Rows.Clear();
        ScheduleMatrixRows.Clear();
        ErrorMessage = null;
        StatusMessage = "Vous avez été déconnecté.";
        NotifyResultState();
    }

    private void BuildModulesForUser(CampusUser user)
    {
        Modules.Clear();
        var role = CampusContract.NormalizeRole(user.Role);
        var items = new List<CampusModuleItem>
        {
            new("courses", "Cours & UE", "Pédagogie", "Unités d’enseignement publiées sur Firestore.", "academic_courses", "courses.png"),
            new("schedule", "Emploi du temps", "Pédagogie", "Séances et horaires officiels du campus.", "academic_schedules", "schedule.png"),
            new("enrollments", "Inscriptions", "Pédagogie", "Suivi des inscriptions pédagogiques.", "academic_enrollments", "inscriptions.png"),
            new("assignments", "Devoirs", "Pédagogie", "Travaux et échéances publiés.", "academic_assignments", "assignments.png"),
            new("submissions", "Dépôts", "Pédagogie", "Rendus académiques enregistrés.", "academic_submissions", "assignments.png"),
            new("grades", "Notes & résultats", "Pédagogie", "Résultats académiques validés.", "academic_grades", "grades.png"),
            new("attendance", "Présences", "Campus", "Relevés de présence.", "attendance_records", "attendance.png"),
            new("sessions", "Séances d’appel", "Campus", "Registre des séances d’émargement.", "attendance_sessions", "coordination.png"),
            new("classrooms", "Salles", "Campus", "Salles de cours et capacités.", "classrooms", "rooms.png"),
            new("library", "Bibliothèque", "Campus", "Ressources académiques publiées.", "academic_library", "library.png"),
            new("notifications", "Notifications", "Général", "Annonces institutionnelles.", "notifications", "notifications.png"),
            new("scholarships", "Bourses", "Services", "Dispositifs de bourses publiés.", "scholarships", "bourses.png"),
        };

        if (role is "student" or "admin")
            items.Add(new("tuition", "Frais de scolarité", "Services", "Paiements et reçus institutionnels.", "tuition_payments", "paiements.png"));
        if (role == "admin")
            items.Add(new("directory", "Annuaire", "Administration", "Annuaire universitaire (admin).", "users", "students.png"));

        foreach (var item in items) Modules.Add(item);
    }

    private async Task LoadSelectedModuleAsync()
    {
        if (SelectedModule?.Collection is null) return;
        IsBusy = true;
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var data = await _firestore.ListAsync(SelectedModule.Collection);
            _allRows.Clear();
            _allRows.AddRange(data);
            RebuildDependentFilters();
            ApplyFilter();
        }
        catch (Exception ex)
        {
            _allRows.Clear();
            Rows.Clear();
            ErrorMessage = FriendlyError(ex);
            NotifyResultState();
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    private void ApplyFilter()
    {
        Rows.Clear();
        var q = SearchQuery.Trim();
        var filtered = _allRows.Where(row =>
            (string.IsNullOrEmpty(SelectedFacultyFilter) || row.FacultyCodeDisplay.Equals(SelectedFacultyFilter, StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrEmpty(SelectedProgramFilter) || row.FieldValue("programId").Equals(SelectedProgramFilter, StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrEmpty(SelectedLevelFilter) || row.FieldValue("level").Equals(SelectedLevelFilter, StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrEmpty(SelectedTypeFilter) || row.SessionType.Equals(SelectedTypeFilter, StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrEmpty(SelectedCategoryFilter) || row.KindDisplay.Equals(SelectedCategoryFilter, StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrEmpty(q) || row.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || row.Subtitle.Contains(q, StringComparison.OrdinalIgnoreCase) || (row.Status?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) || row.Fields.Values.Any(v => v.Contains(q, StringComparison.OrdinalIgnoreCase))));
        var sorted = CampusTableHelper.SortRows(filtered, SelectedSortOption?.Key, IsSortDescending);
        foreach (var row in sorted)
        {
            Rows.Add(row);
        }
        var matrix = CampusTableHelper.BuildWeeklyMatrix(Rows);
        ScheduleMatrixRows.Clear(); foreach (var slot in matrix) ScheduleMatrixRows.Add(slot);
        ScheduleSummaryText = CampusTableHelper.ComputeScheduleSummary(Rows); OnPropertyChanged(nameof(ScheduleSummaryText));
        OnPropertyChanged(nameof(IsEmpty));
        NotifyResultState();
    }

    private bool IsValidStudentProfile() =>
        !string.IsNullOrWhiteSpace(FullName) && !string.IsNullOrWhiteSpace(UniversityId)
        && !string.IsNullOrWhiteSpace(FacultyId) && !string.IsNullOrWhiteSpace(ProgramId)
        && !string.IsNullOrWhiteSpace(Level) && !string.IsNullOrWhiteSpace(StudentNumber);

    private static bool IsValidEmail(string? email) =>
        !string.IsNullOrWhiteSpace(email)
        && System.Net.Mail.MailAddress.TryCreate(email.Trim(), out var parsed)
        && string.Equals(parsed.Address, email.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string FriendlyError(Exception ex)
    {
        var message = ex.Message.Trim();
        if (message.Contains("network", StringComparison.OrdinalIgnoreCase)
            || message.Contains("socket", StringComparison.OrdinalIgnoreCase)
            || message.Contains("connexion", StringComparison.OrdinalIgnoreCase))
            return "Connexion au service impossible. Vérifiez votre accès Internet puis réessayez.";
        if (message.Contains("invalid login credentials", StringComparison.OrdinalIgnoreCase)
            || message.Contains("invalid password", StringComparison.OrdinalIgnoreCase)
            || message.Contains("email not found", StringComparison.OrdinalIgnoreCase))
            return "E-mail ou mot de passe incorrect.";
        if (message.Contains("already exists", StringComparison.OrdinalIgnoreCase)
            || message.Contains("email exists", StringComparison.OrdinalIgnoreCase))
            return "Un compte utilise déjà cette adresse e-mail.";
        return string.IsNullOrWhiteSpace(message) ? "Une erreur est survenue. Réessayez." : message;
    }
}
