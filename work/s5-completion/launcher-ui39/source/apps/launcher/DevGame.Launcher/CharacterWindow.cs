using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using System.ComponentModel;
namespace DevGame.Launcher;

public sealed class CharacterModel : INotifyPropertyChanged
{
    private readonly CharacterCoordinator coordinator; public bool Busy { get; private set; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public long Generation => coordinator.Generation;
    public string Status => coordinator.Status; public CharacterProfile? Profile => coordinator.Profile; public bool Pending => coordinator.HasPending;
    public CharacterModel(CharacterCoordinator coordinator) { this.coordinator = coordinator; coordinator.Changed += () => Dispatcher.UIThread.Post(() => PropertyChanged?.Invoke(this, new(null))); }
    public async Task RunAsync(Func<CharacterCoordinator, Task> action) { if (Busy) return; Busy = true; PropertyChanged?.Invoke(this, new(null)); try { await action(coordinator); } finally { Busy = false; PropertyChanged?.Invoke(this, new(null)); } }
    public void Cancel() => coordinator.Cancel(); public ValueTask CloseAsync() => coordinator.DisposeAsync();
}
public sealed class CharacterWindow : Window
{
    public CharacterWindow(CharacterModel model, IReadOnlyList<ServerProfile> profiles)
    {
        Title = "DevGame · RP-персонаж · технический образец"; Width = 760; Height = 740; MinWidth = 640; MinHeight = 600; Background = new SolidColorBrush(Color.Parse("#111820")); Foreground = Brushes.White;
        var server = new ComboBox { ItemsSource = profiles.Select(p => p.Name).ToArray(), MinWidth = 280, SelectedIndex = profiles.Count > 0 ? 0 : -1, Foreground = Brushes.Black, Background = Brushes.White };
        var status = new TextBlock { Text = profiles.Count == 0 ? "Доверенный тестовый профиль не установлен или повреждён; подключение закрыто" : model.Status, TextWrapping = TextWrapping.Wrap, MinHeight = 48 }; var uid = new TextBlock { Text = "RP-UID появится после создания", FontSize = 13, Foreground = Brushes.LightSteelBlue };
        TextBox Field(string watermark, bool multiline = false) => new() { PlaceholderText = watermark, AcceptsReturn = multiline, MinHeight = multiline ? 100 : 38, TextWrapping = TextWrapping.Wrap };
        var given = Field("Имя"); var family = Field("Фамилия"); var call = Field("Позывной"); var bio = Field("Биография", true);
        var choose = new Button { Content = "Выбрать сервер", MinHeight = 40 }; var read = new Button { Content = "Перечитать", MinHeight = 40 }; var create = new Button { Content = "Создать", MinHeight = 40 }; var save = new Button { Content = "Сохранить данные", MinHeight = 40 }; var retry = new Button { Content = "Повторить запись", MinHeight = 40 }; var renew = new Button { Content = "Продлить допуск", MinHeight = 40 }; var cancel = new Button { Content = "Отменить / сбросить", MinHeight = 40 };
        CharacterDraft Draft() => new(given.Text ?? "", family.Text ?? "", call.Text ?? "", bio.Text ?? "");
        void LoadFields() { if (model.Profile is not { } p) return; given.Text = p.GivenName; family.Text = p.FamilyName; call.Text = p.CallSign; bio.Text = p.Biography; }
        choose.Click += async (_, _) => { if (server.SelectedIndex < 0) return; await model.RunAsync(c => c.SelectAsync(profiles[server.SelectedIndex])); LoadFields(); };
        read.Click += async (_, _) => { await model.RunAsync(c => c.ReloadAsync()); LoadFields(); };
        create.Click += async (_, _) => { await model.RunAsync(c => c.CreateAsync(Draft())); if (model.Status.StartsWith("Профиль сохранён")) LoadFields(); };
        save.Click += async (_, _) => { await model.RunAsync(c => c.PatchAsync(Draft())); if (model.Status.StartsWith("Профиль сохранён")) LoadFields(); };
        retry.Click += async (_, _) => { await model.RunAsync(c => c.RetryAsync()); if (model.Status.StartsWith("Профиль сохранён")) LoadFields(); };
        renew.Click += async (_, _) => await model.RunAsync(c => c.RenewAsync()); cancel.Click += (_, _) => model.Cancel();
        long displayedGeneration = model.Generation;
        model.PropertyChanged += (_, _) => { if (displayedGeneration != model.Generation) { displayedGeneration = model.Generation; given.Text = ""; family.Text = ""; call.Text = ""; bio.Text = ""; } server.IsEnabled = !model.Busy; given.IsEnabled = !model.Busy; family.IsEnabled = !model.Busy; call.IsEnabled = !model.Busy; bio.IsEnabled = !model.Busy; status.Text = model.Status; uid.Text = model.Profile is { } p ? p.RpUid + " · ревизия " + p.Revision : "RP-UID появится после создания"; foreach (var b in new[] { choose, read, create, save, retry, renew }) b.IsEnabled = !model.Busy; retry.IsEnabled = !model.Busy && model.Pending; };
        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(32),
                Spacing = 14,
                Children ={
            new TextBlock{Text="RP-персонаж сервера",FontSize=28,FontWeight=FontWeight.SemiBold},
            new TextBlock{Text="Технический образец · персонаж выбранного сервера",Foreground=Brushes.LightGray},
            new StackPanel{Orientation=Orientation.Horizontal,Spacing=12,Children={server,choose}},status,uid,
            new TextBlock{Text="Имя / фамилия / позывной"},given,family,call,new TextBlock{Text="Биография"},bio,
            new TextBlock{Text="Мужской стартовый вариант · изменение внешности закрыто сервером. Live 3D-preview не подключён.",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightGray},
            new StackPanel{Orientation=Orientation.Horizontal,Spacing=10,Children={create,save,read}},
            new StackPanel{Orientation=Orientation.Horizontal,Spacing=10,Children={retry,renew,cancel}}
        }
            }
        };
        Closed += async (_, _) => await model.CloseAsync();
    }
}
