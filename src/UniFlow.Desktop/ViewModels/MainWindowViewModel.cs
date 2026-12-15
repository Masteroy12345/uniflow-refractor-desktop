using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Styling;
using Avalonia.Threading;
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
    private readonly VisioHubService _visioHub;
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
    [ObservableProperty] private CampusRow? _selectedRow;
    [ObservableProperty] private bool _isPendingOnlyFilter;
    [ObservableProperty] private string? _selectedValidationCategory;
    [ObservableProperty] private string? _selectedUserRoleToAssign;
    [ObservableProperty] private Uy1FacultyOption? _selectedEditFaculty;
    [ObservableProperty] private Uy1ProgramOption? _selectedEditProgram;
    [ObservableProperty] private string? _selectedEditLevel;
    [ObservableProperty] private string _editStudentNumber = string.Empty;
    [ObservableProperty] private VisioRoomSummary? _selectedVisioRoom;
    [ObservableProperty] private string _visioConnectionStatus = "Prêt · Cloud visio.plastitrace.site";
    [ObservableProperty] private bool _isVisioConnected;
    [ObservableProperty] private string _newVisioRoomCode = string.Empty;
    [ObservableProperty] private string _newVisioRoomTitle = string.Empty;
    [ObservableProperty] private string _visioChatInput = string.Empty;
    public ObservableCollection<VisioRoomSummary> VisioRooms { get; } = [];
    public ObservableCollection<VisioPeerSummary> VisioPeers { get; } = [];
    public ObservableCollection<VisioChatEntry> VisioChatMessages { get; } = [];
    public bool IsVisioModule => SelectedModule?.Key == "visio";
    public bool IsStandardDataModule => !IsVisioModule;
    public string ActiveVisioDirectUrl => VisioHubService.BuildDirectVideoUrl(SelectedVisioRoom?.Id ?? "INF204-AMPHI");
    private IReadOnlyList<AdminValidationAction> _selectedActions = [];
    public ObservableCollection<string> ValidationCategoryFilters { get; } = [];
    public IReadOnlyList<string> AvailableRoles => AdminValidationRules.AllowedRoles;
    public IReadOnlyList<Uy1FacultyOption> EditFaculties => Uy1Catalog.Universities.FirstOrDefault(u => u.Id == CurrentUser?.UniversityId)?.Faculties ?? Uy1Catalog.Universities[0].Faculties;
    public IReadOnlyList<Uy1ProgramOption> EditPrograms => SelectedEditFaculty?.Programs ?? [];
    public IReadOnlyList<string> EditLevels => SelectedEditProgram?.Levels ?? [];
    public int PendingValidationsCount => _allRows.Count(r => AdminValidationRules.IsPending(r, r.SourceCollection));
    public bool IsValidationsModule => SelectedModule?.Key == "validations";
    public bool CanBulkApprovePending => IsValidationsModule && PendingValidationsCount > 0;
    public bool HasPrimaryAction => _selectedActions.Count > 0;
    public string PrimaryActionLabel => _selectedActions.ElementAtOrDefault(0)?.Label ?? string.Empty;
    public bool HasSecondaryAction => _selectedActions.Count > 1;
    public string SecondaryActionLabel => _selectedActions.ElementAtOrDefault(1)?.Label ?? string.Empty;
    public bool HasDangerAction => _selectedActions.Count > 2;
    public string DangerActionLabel => _selectedActions.ElementAtOrDefault(2)?.Label ?? string.Empty;
    public bool CanManageSelectedUser => CurrentUser is { } current && CampusContract.NormalizeRole(current.Role) == "admin" && SelectedRow?.SourceCollection == "users" && SelectedRow.Id != current.Uid && SelectedRow.FieldValue("uid") != current.Uid;
    public bool CanShowValidationPanel => !IsVisioModule && SelectedRow is not null && (HasPrimaryAction || HasSecondaryAction || HasDangerAction || CanManageSelectedUser);
    public string SelectedRowSummary => SelectedRow is null ? string.Empty : string.Join(" · ", new[] { SelectedRow.Subtitle, SelectedRow.FieldValue("email"), SelectedRow.FieldValue("studentNumber") }.Where(v => !string.IsNullOrWhiteSpace(v)));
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
    public bool CanShowMatrixView => !IsVisioModule && SelectedModule?.Collection == "academic_schedules";
    public bool HasFacultyFilter => FacultyFilters.Count > 1;
    public bool HasProgramFilter => ProgramFilters.Count > 1;
    public bool HasLevelFilter => LevelFilters.Count > 1;
    public bool HasTypeFilter => TypeFilters.Count > 1;
    public bool HasCategoryFilter => CategoryFilters.Count > 1;
    public bool HasAnyActiveFilter => new[] { SelectedFacultyFilter, SelectedProgramFilter, SelectedLevelFilter, SelectedTypeFilter, SelectedCategoryFilter }.Any(v => !string.IsNullOrEmpty(v));
    public bool IsMatrixViewVisible => !IsVisioModule && IsMatrixView && !IsBusy && !HasError && Rows.Count > 0;
    public bool IsTableViewVisible => !IsVisioModule && IsTableView && !IsBusy && !HasError && Rows.Count > 0;
    public bool IsCardsViewVisible => !IsVisioModule && IsCardsView && !IsBusy && !HasError && Rows.Count > 0;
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
    public bool IsEmpty => !IsVisioModule && !IsBusy && Rows.Count == 0 && !HasError;
    public bool HasNoSearchResults => !IsVisioModule && IsEmpty && !HasError && (HasSearchQuery || HasAnyActiveFilter) && _allRows.Count > 0 && Rows.Count == 0;
    public bool HasNoDocuments => !IsVisioModule && IsEmpty && !HasSearchQuery && !HasAnyActiveFilter;
    public string ThemeToggleLabel => IsDarkTheme ? "Mode clair" : "Mode sombre";
    public string ResultsSummary =>
        IsVisioModule
            ? $"{VisioRooms.Count} salle{(VisioRooms.Count > 1 ? "s" : "")} Visio"
            : HasSearchQuery || HasAnyActiveFilter
                ? $"{Rows.Count} / {_allRows.Count} documents"
                : _allRows.Count == 0
                    ? "0 document"
                    : $"{Rows.Count} document{(Rows.Count > 1 ? "s" : "")}";

    public ObservableCollection<CampusModuleItem> Modules { get; } = [];
    public ObservableCollection<CampusRow> Rows { get; } = [];

    public MainWindowViewModel(FirebaseAuthService auth, CampusFirestoreService firestore, VisioHubService? visioHub = null)
    {
        _auth = auth;
        _firestore = firestore;
        _visioHub = visioHub ?? new VisioHubService();

        _visioHub.ConnectionStateChanged += (connected, text) => RunOnUi(() =>
        {
            IsVisioConnected = connected;
            VisioConnectionStatus = text;
        });

        _visioHub.WelcomeReceived += (_, peers, messages) => RunOnUi(() =>
        {
            VisioPeers.Clear();
            foreach (var p in peers) VisioPeers.Add(p);
            VisioChatMessages.Clear();
            foreach (var m in messages) VisioChatMessages.Add(m);
        });

        _visioHub.PeerJoined += peer => RunOnUi(() =>
        {
            var existing = VisioPeers.FirstOrDefault(p => p.Id == peer.Id);
            if (existing is not null) VisioPeers.Remove(existing);
            VisioPeers.Add(peer);
        });

        _visioHub.PeerLeft += peerId => RunOnUi(() =>
        {
            var existing = VisioPeers.FirstOrDefault(p => p.Id == peerId);
            if (existing is not null) VisioPeers.Remove(existing);
        });

        _visioHub.PeerStateChanged += (peerId, micOn, camOn, handRaised) => RunOnUi(() =>
        {
            for (var i = 0; i < VisioPeers.Count; i++)
            {
                var p = VisioPeers[i];
                if (p.Id == peerId)
                {
                    VisioPeers[i] = p with
                    {
                        MicOn = micOn ?? p.MicOn,
                        CamOn = camOn ?? p.CamOn,
                        HandRaised = handRaised ?? p.HandRaised,
                    };
                    break;
                }
            }
        });

        _visioHub.ChatReceived += msg => RunOnUi(() =>
        {
            if (!VisioChatMessages.Any(m => m.Id == msg.Id))
                VisioChatMessages.Add(msg);
        });
    }

    private static void RunOnUi(Action action)
    {
        if (Application.Current is null)
            action();
        else
            Dispatcher.UIThread.Post(action);
    }

    partial void OnSelectedVisioRoomChanged(VisioRoomSummary? value) =>
        OnPropertyChanged(nameof(ActiveVisioDirectUrl));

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
    partial void OnSelectedValidationCategoryChanged(string? value) => ApplyFilter();
    partial void OnIsPendingOnlyFilterChanged(bool value) => ApplyFilter();
    partial void OnSelectedEditFacultyChanged(Uy1FacultyOption? value) { OnPropertyChanged(nameof(EditPrograms)); SelectedEditProgram = value?.Programs.FirstOrDefault(); }
    partial void OnSelectedEditProgramChanged(Uy1ProgramOption? value) { OnPropertyChanged(nameof(EditLevels)); SelectedEditLevel = value?.Levels.FirstOrDefault(); }
    partial void OnSelectedRowChanged(CampusRow? value)
    {
        var collection = value?.SourceCollection;
        if (string.IsNullOrWhiteSpace(collection)) collection = SelectedModule?.Collection ?? string.Empty;
        _selectedActions = value is not null && CurrentUser is not null ? AdminValidationRules.GetActions(collection, value, CurrentUser.Role, CurrentUser.Uid) : [];
        OnPropertyChanged(nameof(HasPrimaryAction)); OnPropertyChanged(nameof(PrimaryActionLabel)); OnPropertyChanged(nameof(HasSecondaryAction));
        OnPropertyChanged(nameof(SecondaryActionLabel)); OnPropertyChanged(nameof(HasDangerAction)); OnPropertyChanged(nameof(DangerActionLabel));
        OnPropertyChanged(nameof(CanShowValidationPanel)); OnPropertyChanged(nameof(SelectedRowSummary)); OnPropertyChanged(nameof(CanManageSelectedUser));
        if (value is not null && collection == "users" && CanManageSelectedUser) InitializeUserEditor(value);
    }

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
        SelectedRow = null;
        SelectedFacultyFilter = SelectedProgramFilter = SelectedLevelFilter = SelectedTypeFilter = SelectedCategoryFilter = null;
        _allRows.Clear();
        Rows.Clear();
        ScheduleMatrixRows.Clear();
        RebuildDependentFilters();
        IsSortDescending = false;
        ViewMode = value?.Collection switch { "academic_schedules" => "matrix", "academic_courses" or "classrooms" => "table", _ => "cards" };
        SelectedSortOption = SortOptions.FirstOrDefault(o => o.Key == (value?.Collection == "academic_schedules" ? "schedule" : value?.Collection == "classrooms" ? "capacity" : "default"));
        OnPropertyChanged(nameof(CanShowMatrixView));
        OnPropertyChanged(nameof(IsValidationsModule));
        OnPropertyChanged(nameof(IsVisioModule));
        OnPropertyChanged(nameof(IsStandardDataModule));
        OnPropertyChanged(nameof(CanBulkApprovePending));
        if (value?.Key != "visio" && IsVisioConnected)
            _ = _visioHub.DisconnectAsync();
        NotifyResultState();
        if (value is not null && IsAuthenticated)
            _ = LoadSelectedModuleAsync();
    }

    private void InitializeUserEditor(CampusRow row)
    {
        SelectedUserRoleToAssign = AdminValidationRules.AllowedRoles.Contains(row.FieldValue("role"), StringComparer.Ordinal) ? row.FieldValue("role") : "student";
        var faculty = EditFaculties.FirstOrDefault(f => f.Id == row.FieldValue("facultyId")) ?? EditFaculties.FirstOrDefault();
        SelectedEditFaculty = faculty;
        SelectedEditProgram = faculty?.Programs.FirstOrDefault(p => p.Id == row.FieldValue("programId")) ?? faculty?.Programs.FirstOrDefault();
        SelectedEditLevel = EditLevels.Contains(row.FieldValue("level")) ? row.FieldValue("level") : EditLevels.FirstOrDefault();
        EditStudentNumber = row.FieldValue("studentNumber");
        OnPropertyChanged(nameof(EditFaculties));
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
        OnPropertyChanged(nameof(IsVisioModule));
        OnPropertyChanged(nameof(IsStandardDataModule));
        OnPropertyChanged(nameof(ActiveVisioDirectUrl));
        OnPropertyChanged(nameof(HasAnyActiveFilter));
        OnPropertyChanged(nameof(HasNoSearchResults));
        OnPropertyChanged(nameof(HasNoDocuments));
        OnPropertyChanged(nameof(CanShowValidationPanel));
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
        _ = _visioHub.DisconnectAsync();
        _auth.Logout();
        SelectedRow = null;
        CurrentUser = null;
        IsAuthenticated = false;
        IsVisioConnected = false;
        VisioRooms.Clear();
        VisioPeers.Clear();
        VisioChatMessages.Clear();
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
            new("visio", "Visioconférence", "Communication", "Salles vidéo HD WebRTC, chat temps réel et relais visio.plastitrace.site.", null, "visio.png"),
            new("library", "Bibliothèque", "Campus", "Ressources académiques publiées.", "academic_library", "library.png"),
            new("notifications", "Notifications", "Général", "Annonces institutionnelles.", "notifications", "notifications.png"),
            new("scholarships", "Bourses", "Services", "Dispositifs de bourses publiés.", "scholarships", "bourses.png"),
        };

        if (role is "student" or "admin")
            items.Add(new("tuition", "Frais de scolarité", "Services", "Paiements et reçus institutionnels.", "tuition_payments", "paiements.png"));
        if (role == "admin")
            items.Insert(0, new("validations", "Validations", "Administration", "Centre de validation campus (comptes, inscriptions, paiements, cours, notes).", null, "coordination.png"));
        if (role == "admin")
            items.Add(new("directory", "Annuaire", "Administration", "Annuaire universitaire (admin).", "users", "students.png"));

        foreach (var item in items) Modules.Add(item);
    }

    private async Task LoadSelectedModuleAsync()
    {
        if (SelectedModule is null || (SelectedModule.Collection is null && SelectedModule.Key is not ("validations" or "visio"))) return;
        IsBusy = true;
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            _allRows.Clear();
            if (SelectedModule.Key == "visio")
            {
                var rooms = await _visioHub.ListRoomsAsync();
                var prevId = SelectedVisioRoom?.Id;
                VisioRooms.Clear();
                foreach (var r in rooms) VisioRooms.Add(r);
                SelectedVisioRoom = VisioRooms.FirstOrDefault(r => r.Id == prevId) ?? VisioRooms.FirstOrDefault();
                NotifyResultState();
                return;
            }
            if (SelectedModule.Key == "validations")
            {
                var failures = new List<Exception>();
                var loadedCollections = new List<string>();
                foreach (var collection in AdminValidationRules.ValidatableCollections)
                {
                    try { _allRows.AddRange(await _firestore.ListAsync(collection)); loadedCollections.Add(collection); }
                    catch (Exception ex) { failures.Add(ex); }
                }
                ValidationCategoryFilters.Clear(); ValidationCategoryFilters.Add("Toutes");
                foreach (var collection in AdminValidationRules.ValidatableCollections.Where(loadedCollections.Contains)) ValidationCategoryFilters.Add(AdminValidationRules.LabelForCollection(collection));
                SelectedValidationCategory = "Toutes";
                if (loadedCollections.Count == 0) throw new InvalidOperationException("Aucune collection de validation n’a pu être chargée.", failures.FirstOrDefault());
                if (ViewMode == "matrix") ViewMode = "table";
            }
            else _allRows.AddRange(await _firestore.ListAsync(SelectedModule.Collection!));
            RebuildDependentFilters();
            ApplyFilter();
            OnPropertyChanged(nameof(PendingValidationsCount)); OnPropertyChanged(nameof(CanBulkApprovePending));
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
            (!IsValidationsModule || (SelectedValidationCategory is null or "Toutes" || AdminValidationRules.LabelForCollection(row.SourceCollection) == SelectedValidationCategory) && (!IsPendingOnlyFilter || AdminValidationRules.IsPending(row, row.SourceCollection))) &&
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
        if (SelectedRow is not null && !Rows.Contains(SelectedRow)) SelectedRow = null;
        var matrix = CampusTableHelper.BuildWeeklyMatrix(Rows);
        ScheduleMatrixRows.Clear(); foreach (var slot in matrix) ScheduleMatrixRows.Add(slot);
        ScheduleSummaryText = CampusTableHelper.ComputeScheduleSummary(Rows); OnPropertyChanged(nameof(ScheduleSummaryText));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(PendingValidationsCount)); OnPropertyChanged(nameof(CanBulkApprovePending));
        NotifyResultState();
    }

    [RelayCommand] private Task PrimaryActionAsync() => ExecuteSelectedActionAsync(_selectedActions.ElementAtOrDefault(0));
    [RelayCommand] private Task SecondaryActionAsync() => ExecuteSelectedActionAsync(_selectedActions.ElementAtOrDefault(1));
    [RelayCommand] private Task DangerActionAsync() => ExecuteSelectedActionAsync(_selectedActions.ElementAtOrDefault(2));

    private async Task ExecuteSelectedActionAsync(AdminValidationAction? action)
    {
        if (IsBusy || SelectedRow is null || action is null || !AdminValidationRules.ValidatableCollections.Contains(SelectedRow.SourceCollection, StringComparer.Ordinal)) return;
        ErrorMessage = null;
        IsBusy = true;
        try
        {
            var row = SelectedRow;
            await _firestore.PatchDocumentAsync(row.SourceCollection, row.Id, action.Patch, row.FieldValue("uid"));
            var recipient = row.FieldValue("studentUid"); if (string.IsNullOrWhiteSpace(recipient)) recipient = row.FieldValue("uid");
            await _firestore.TryNotifyStudentAsync(recipient, action.NotifyTitle, action.NotifyMessage);
            await LoadSelectedModuleAsync();
            StatusMessage = action.NotifyMessage;
        }
        catch (Exception ex) { ErrorMessage = FriendlyError(ex); }
        finally { IsBusy = false; }
    }

    [RelayCommand] private Task ApproveSelectedAsync() => RunNamedSelectedActionAsync("approve");
    [RelayCommand] private Task RejectSelectedAsync() => RunNamedSelectedActionAsync("reject");
    private Task RunNamedSelectedActionAsync(string id) => ExecuteSelectedActionAsync(_selectedActions.FirstOrDefault(a => a.Id == id));

    [RelayCommand]
    private async Task BulkApprovePendingAsync()
    {
        if (IsBusy || !IsValidationsModule) return;
        ErrorMessage = null;
        IsBusy = true;
        try
        {
        var pending = _allRows.Where(r => r.SourceCollection == "academic_enrollments" && AdminValidationRules.IsPending(r, r.SourceCollection)).ToList();
        foreach (var row in pending) await _firestore.PatchDocumentAsync(row.SourceCollection, row.Id, new Dictionary<string, object> { ["status"] = "approved" }, row.FieldValue("uid"));
        await LoadSelectedModuleAsync(); StatusMessage = $"{pending.Count} inscription(s) approuvée(s).";
        }
        catch (Exception ex) { ErrorMessage = FriendlyError(ex); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task ToggleUserStatusSelectedAsync()
    {
        if (IsBusy || !CanManageSelectedUser || SelectedRow is null) return;
        ErrorMessage = null; IsBusy = true;
        try
        {
        var status = SelectedRow.Status?.Trim().Equals("active", StringComparison.OrdinalIgnoreCase) == true ? "suspended" : "active";
        await _firestore.PatchDocumentAsync("users", SelectedRow.Id, new Dictionary<string, object> { ["status"] = status }, SelectedRow.FieldValue("uid"));
        await LoadSelectedModuleAsync(); StatusMessage = "Statut du compte mis à jour.";
        }
        catch (Exception ex) { ErrorMessage = FriendlyError(ex); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task ApplyUserRoleSelectedAsync()
    {
        if (IsBusy || !CanManageSelectedUser || SelectedRow is null || string.IsNullOrWhiteSpace(SelectedUserRoleToAssign)) return;
        ErrorMessage = null; IsBusy = true;
        try
        {
        await _firestore.PatchDocumentAsync("users", SelectedRow.Id, new Dictionary<string, object> { ["role"] = SelectedUserRoleToAssign }, SelectedRow.FieldValue("uid"));
        await LoadSelectedModuleAsync(); StatusMessage = "Rôle du compte mis à jour.";
        }
        catch (Exception ex) { ErrorMessage = FriendlyError(ex); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task SaveSelectedUserCursusAsync()
    {
        if (IsBusy || !CanManageSelectedUser || SelectedRow is null) return;
        ErrorMessage = null; IsBusy = true;
        try
        {
        var patch = new Dictionary<string, object>();
        if (SelectedEditFaculty is not null) patch["facultyId"] = SelectedEditFaculty.Id;
        if (SelectedEditProgram is not null) patch["programId"] = SelectedEditProgram.Id;
        if (!string.IsNullOrWhiteSpace(SelectedEditLevel)) patch["level"] = SelectedEditLevel;
        if (!string.IsNullOrWhiteSpace(EditStudentNumber)) patch["studentNumber"] = EditStudentNumber.Trim();
        await _firestore.PatchDocumentAsync("users", SelectedRow.Id, patch, SelectedRow.FieldValue("uid"));
        await LoadSelectedModuleAsync(); StatusMessage = "Cursus du compte enregistré.";
        }
        catch (Exception ex) { ErrorMessage = FriendlyError(ex); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task JoinSelectedVisioRoomAsync()
    {
        if (SelectedVisioRoom is null || CurrentUser is null) return;
        ErrorMessage = null;
        try
        {
            await _visioHub.ConnectRoomAsync(SelectedVisioRoom.Id, CurrentUser.DisplayName, CurrentUser.Role);
            StatusMessage = $"Connecté au canal Visio {SelectedVisioRoom.Id} sur visio.plastitrace.site.";
        }
        catch (Exception ex)
        {
            ErrorMessage = FriendlyError(ex);
        }
    }

    [RelayCommand]
    private async Task LeaveVisioRoomAsync()
    {
        await _visioHub.DisconnectAsync();
        VisioPeers.Clear();
        StatusMessage = "Canal Visio quitté.";
    }

    [RelayCommand]
    private async Task CreateVisioRoomAsync()
    {
        if (CurrentUser is null) return;
        var code = string.IsNullOrWhiteSpace(NewVisioRoomCode) ? $"UY1-{DateTimeOffset.UtcNow.ToUnixTimeSeconds() % 10000}" : NewVisioRoomCode.Trim();
        var title = string.IsNullOrWhiteSpace(NewVisioRoomTitle) ? $"Séance {code}" : NewVisioRoomTitle.Trim();
        ErrorMessage = null;
        IsBusy = true;
        try
        {
            var created = await _visioHub.CreateRoomAsync(code, title, CurrentUser.DisplayName, code);
            await LoadSelectedModuleAsync();
            if (created is not null)
                SelectedVisioRoom = VisioRooms.FirstOrDefault(r => r.Id == created.Id) ?? created;
            NewVisioRoomCode = string.Empty;
            NewVisioRoomTitle = string.Empty;
            StatusMessage = $"Salle {code} créée sur visio.plastitrace.site.";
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
    private async Task SendVisioChatAsync()
    {
        if (string.IsNullOrWhiteSpace(VisioChatInput)) return;
        var text = VisioChatInput.Trim();
        VisioChatInput = string.Empty;
        try
        {
            if (!IsVisioConnected && SelectedVisioRoom is not null && CurrentUser is not null)
                await _visioHub.ConnectRoomAsync(SelectedVisioRoom.Id, CurrentUser.DisplayName, CurrentUser.Role);
            await _visioHub.SendChatAsync(text);
        }
        catch (Exception ex)
        {
            ErrorMessage = FriendlyError(ex);
        }
    }

    [RelayCommand]
    private void OpenSelectedVisioInBrowser()
    {
        try
        {
            Process.Start(new ProcessStartInfo(ActiveVisioDirectUrl) { UseShellExecute = true });
            StatusMessage = $"Salle vidéo HD ouverte dans votre navigateur ({ActiveVisioDirectUrl}).";
        }
        catch (Exception ex)
        {
            ErrorMessage = FriendlyError(ex);
        }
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
