using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Themes.Simple;
using Avalonia.Threading;
using System.ComponentModel;

namespace DevGame.Launcher;

internal static class Program
{
    [STAThread] public static void Main(string[] args) => AppBuilder.Configure<LauncherApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}
public sealed class LauncherApp : Application
{
    public override void Initialize() => Styles.Add(new SimpleTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new S1Window();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
public sealed class LoginViewModel : INotifyPropertyChanged
{
    private readonly LoginCoordinator coordinator;
    private bool busy;
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Status => coordinator.Status;
    public bool Busy => busy;
    public LoginViewModel(LoginCoordinator coordinator)
    {
        this.coordinator = coordinator;
        coordinator.StatusChanged += _ => Dispatcher.UIThread.Post(() => PropertyChanged?.Invoke(this, new(nameof(Status))));
    }
    public async Task RunAsync(Func<LoginCoordinator, Task> action)
    {
        if (busy) return; busy = true; PropertyChanged?.Invoke(this, new(nameof(Busy)));
        try { await action(coordinator); }
        finally { busy = false; PropertyChanged?.Invoke(this, new(nameof(Busy))); PropertyChanged?.Invoke(this, new(nameof(Status))); }
    }
    public void Cancel() => coordinator.Cancel();
    public ValueTask CloseAsync() => coordinator.DisposeAsync();
}
public sealed class LoginWindow : Window
{
    private bool allowClose;
    public LoginWindow(LoginViewModel model, Func<Window>? characterFactory = null)
    {
        Title = "DevGame · вход в платформу"; Width = 720; Height = 480; MinWidth = 600; MinHeight = 420;
        Background = new SolidColorBrush(Color.Parse("#111820")); Foreground = Brushes.White;
        Window? characterWindow=null;
        var characterButton=new Button{Content="RP-профиль…",MinHeight=38};
        characterButton.Click+=(_,_)=>{if(characterFactory is null)return;if(characterWindow is null){characterWindow=characterFactory();characterWindow.Closed+=(_,_)=>characterWindow=null;characterWindow.Show(this);}else characterWindow.Activate();};
        var status = new TextBlock { Text = model.Status, TextWrapping = TextWrapping.Wrap, FontSize = 17, MinHeight = 64 };
        var enter = new Button { Content = "Войти через браузер", MinHeight = 44 };
        var cancel = new Button { Content = "Отменить", MinHeight = 44 };
        var refresh = new Button { Content = "Обновить сессию", MinHeight = 40 };
        var logout = new Button { Content = "Выйти / повторить выход", MinHeight = 40 };
        enter.Click += async (_, _) => await model.RunAsync(c => c.LoginAsync());
        cancel.Click += (_, _) => model.Cancel();
        refresh.Click += async (_, _) => await model.RunAsync(c => c.RefreshAsync());
        logout.Click += async (_, _) => await model.RunAsync(c => c.LogoutAsync());
        model.PropertyChanged += (_, _) => { status.Text = model.Status; enter.IsEnabled = !model.Busy; refresh.IsEnabled = !model.Busy; logout.IsEnabled = !model.Busy; };
        Content = new StackPanel { Margin = new Thickness(44), Spacing = 20, Children =
        {
            new TextBlock { Text = "DEVGAME", FontSize = 15, Foreground = Brushes.LightSteelBlue, LetterSpacing = 5 },
            new StackPanel{Orientation=Orientation.Horizontal,Spacing=18,Children={new TextBlock { Text = "Вход в платформу", FontSize = 32, FontWeight = FontWeight.SemiBold },characterButton}},
            new TextBlock { Text = "Изолированный тестовый контур · local-test", FontSize = 14, Foreground = Brushes.LightGray },
            status,
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { enter, cancel } },
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { refresh, logout } },
            new TextBlock { Text = "Пароль вводится на странице провайдера в системном браузере.\nЭто образец входа; установка и запуск игры ещё не подключены.", TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Brushes.LightGray }
        }};
        Opened += async (_, _) => await model.RunAsync(c => c.RestoreAsync());
        Closing += async (_, e) => { if (allowClose) return; e.Cancel = true; characterWindow?.Close(); await model.CloseAsync(); allowClose = true; Close(); };
    }
}
