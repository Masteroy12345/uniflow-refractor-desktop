using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using UniFlow.Desktop.Services;
using UniFlow.Desktop.ViewModels;
using UniFlow.Desktop.Views;

namespace UniFlow.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var auth = new FirebaseAuthService();
            var firestore = new CampusFirestoreService(auth);
            desktop.MainWindow = new MainWindow
            {
                DataContext = new MainWindowViewModel(auth, firestore)
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
