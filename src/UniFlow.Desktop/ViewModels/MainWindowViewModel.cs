using System.Collections.ObjectModel;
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
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _email = string.Empty;
    [ObservableProperty] private string _password = string.Empty;
    [ObservableProperty] private string _fullName = string.Empty;
    [ObservableProperty] private string _universityId = string.Empty;
    [ObservableProperty] private string _facultyId = string.Empty;
    [ObservableProperty] private string _programId = string.Empty;
    [ObservableProperty] private string _level = "L1";
    [ObservableProperty] private string _studentNumber = string.Empty;

    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private string? _statusMessage;
    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private CampusUser? _currentUser;
    [ObservableProperty] private CampusModuleItem? _selectedModule;

    public string ProjectBadge => $"Firebase · {AppConfig.ProjectId}";
    public string? ConfigWarning => AppConfig.MissingConfigurationMessage();
    public bool HasConfigWarning => ConfigWarning is not null;
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);
    public bool IsEmpty => !IsBusy && Rows.Count == 0 && !HasError;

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
    }

    partial void OnStatusMessageChanged(string? value) => OnPropertyChanged(nameof(HasStatus));
    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    partial void OnSearchQueryChanged(string value) => ApplyFilter();

    partial void OnSelectedModuleChanged(CampusModuleItem? value)
    {
        if (value is not null && IsAuthenticated)
            _ = LoadSelectedModuleAsync();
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
        if (string.IsNullOrWhiteSpace(Email) || string.IsNullOrWhiteSpace(Password))
        {
            ErrorMessage = "Veuillez renseigner votre adresse e-mail et votre mot de passe.";
            return;
        }

        IsBusy = true;
        try
        {
            var user = await _auth.LoginAsync(Email, Password);
            CurrentUser = user;
            IsAuthenticated = true;
            Password = string.Empty;
            BuildModulesForUser(user);
            SelectedModule = Modules.FirstOrDefault();
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RegisterAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;
        if (string.IsNullOrWhiteSpace(FullName) || string.IsNullOrWhiteSpace(Email) || Password.Length < 8
            || string.IsNullOrWhiteSpace(UniversityId) || string.IsNullOrWhiteSpace(StudentNumber))
        {
            ErrorMessage = "Complétez tous les champs requis (mot de passe de 8 caractères minimum).";
            return;
        }

        IsBusy = true;
        try
        {
            await _auth.RegisterStudentAsync(FullName, Email, Password, UniversityId, FacultyId, ProgramId, Level, StudentNumber);
            Password = string.Empty;
            IsRegisterMode = false;
            StatusMessage = "Demande d’inscription enregistrée (statut pending). Connectez-vous après validation par votre établissement.";
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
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
        ErrorMessage = null;
        StatusMessage = "Vous avez été déconnecté.";
    }

    private void BuildModulesForUser(CampusUser user)
    {
        Modules.Clear();
        var role = CampusContract.NormalizeRole(user.Role);
        var items = new List<CampusModuleItem>
        {
            new("courses", "Cours & UE", "Pédagogie", "Unités d’enseignement publiées sur Firestore.", "academic_courses"),
            new("schedule", "Emploi du temps", "Pédagogie", "Séances et horaires officiels du campus.", "academic_schedules"),
            new("enrollments", "Inscriptions", "Pédagogie", "Suivi des inscriptions pédagogiques.", "academic_enrollments"),
            new("assignments", "Devoirs", "Pédagogie", "Travaux et échéances publiés.", "academic_assignments"),
            new("submissions", "Dépôts", "Pédagogie", "Rendus académiques enregistrés.", "academic_submissions"),
            new("grades", "Notes & résultats", "Pédagogie", "Résultats académiques validés.", "academic_grades"),
            new("attendance", "Présences", "Campus", "Relevés de présence.", "attendance_records"),
            new("sessions", "Séances d’appel", "Campus", "Registre des séances d’émargement.", "attendance_sessions"),
            new("classrooms", "Salles", "Campus", "Salles de cours et capacités.", "classrooms"),
            new("library", "Bibliothèque", "Campus", "Ressources académiques publiées.", "academic_library"),
            new("notifications", "Notifications", "Général", "Annonces institutionnelles.", "notifications"),
            new("scholarships", "Bourses", "Services", "Dispositifs de bourses publiés.", "scholarships"),
        };

        if (role is "student" or "admin")
            items.Add(new("tuition", "Frais de scolarité", "Services", "Paiements et reçus institutionnels.", "tuition_payments"));
        if (role == "admin")
            items.Add(new("directory", "Annuaire", "Administration", "Annuaire universitaire (admin).", "users"));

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
            ApplyFilter();
        }
        catch (Exception ex)
        {
            _allRows.Clear();
            Rows.Clear();
            ErrorMessage = ex.Message;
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
        foreach (var row in _allRows)
        {
            if (string.IsNullOrEmpty(q)
                || row.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                || row.Subtitle.Contains(q, StringComparison.OrdinalIgnoreCase)
                || (row.Status?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false))
            {
                Rows.Add(row);
            }
        }
        OnPropertyChanged(nameof(IsEmpty));
    }
}
