using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace DevGame.Launcher;

public sealed class S1Window : Window
{
    private readonly S1PlatformClient platform;
    private S1GameBridge? bridge;
    private bool busy,allowClose;
    private long operationGeneration;
    private CancellationTokenSource? operation;
    public S1Window()
    {
        platform=new(Environment.GetEnvironmentVariable("DEVGAME_COMMON_URL") ?? "http://127.0.0.1:5080");
        Title="DevGame"; Width=660; Height=620; MinWidth=600; MinHeight=580;
        Background=new SolidColorBrush(Color.Parse("#111820")); Foreground=Brushes.White;
        var login=new TextBox {PlaceholderText="Логин",MaxLength=32};
        var email=new TextBox {PlaceholderText="Email для регистрации",MaxLength=254};
        var password=new TextBox {PlaceholderText="Пароль: 12–128 символов",PasswordChar='●',MaxLength=128};
        var status=new TextBlock {Text="Войдите или создайте аккаунт",TextWrapping=TextWrapping.Wrap,MinHeight=60};
        var enter=new Button {Content="Войти",MinHeight=40};
        var register=new Button {Content="Создать аккаунт",MinHeight=40};
        var launch=new Button {Content="Запустить игру",MinHeight=44,IsEnabled=false};
        var install=new Button {Content="Установить / проверить / восстановить",MinHeight=40};
        var cancel=new Button {Content="Отменить загрузку",MinHeight=40};
        var development=new Button {Content="Development: запустить непроверенный файл",IsVisible=Environment.GetEnvironmentVariable("DEVGAME_ENABLE_UNVERIFIED_CLIENT")=="1",MinHeight=40};
        var stop=new Button {Content="Завершить игру",MinHeight=40};
        var replace=new Button {Content="Завершить прежнюю сессию",MinHeight=40};
        var snapshots=new Button {Content="Мои персонажи · последние копии",MinHeight=40};
        var logout=new Button {Content="Выйти",MinHeight=40};
        void Update(string message) => Dispatcher.UIThread.Post(()=> {status.Text=message;launch.IsEnabled=!busy && platform.Access is not null && bridge?.Running!=true;});
        Action<string> InstallProgress()
        {
            long generation=operationGeneration;
            return message=>Dispatcher.UIThread.Post(()=> {
                // A completed or superseded install must not overwrite the final result.
                if(!busy||generation!=operationGeneration)return;
                status.Text=message;
            });
        }
        async Task Run(Func<Task> action)
        {
            if(busy)return;busy=true;operationGeneration++;operation=new(); enter.IsEnabled=register.IsEnabled=launch.IsEnabled=logout.IsEnabled=stop.IsEnabled=replace.IsEnabled=install.IsEnabled=development.IsEnabled=snapshots.IsEnabled=false;
            try {await action();}
            catch(Exception e) when(e is InstallException or InvalidOperationException or OperationCanceledException or System.Net.Http.HttpRequestException or TaskCanceledException or IOException or System.ComponentModel.Win32Exception) {status.Text=e is InstallException ie ? ie.Message : e is OperationCanceledException ? "Загрузка отменена; прежний клиент сохранён" : e is InvalidOperationException ? e.Message : "Сервис или игра недоступны. Повторите попытку.";}
            finally {operation?.Dispose();operation=null;busy=false;enter.IsEnabled=register.IsEnabled=logout.IsEnabled=stop.IsEnabled=replace.IsEnabled=install.IsEnabled=development.IsEnabled=snapshots.IsEnabled=true;launch.IsEnabled=platform.Access is not null && bridge?.Running!=true;password.Text="";}
        }
        enter.Click+=async (_,_)=>await Run(async ()=> {if(bridge?.Running==true) throw new InvalidOperationException("Сначала завершите игру"); await platform.Login(login.Text ?? "",password.Text ?? "");status.Text="Вход выполнен. Выберите игровой сервер в меню игры.";});
        register.Click+=async (_,_)=>await Run(async ()=> {await platform.Register(login.Text ?? "",email.Text ?? "",password.Text ?? "");status.Text="Аккаунт создан. Войдите, чтобы запустить игру.";});
        launch.Click+=async (_,_)=>await Run(async ()=> {
            if(bridge is not null) await bridge.DisposeAsync();
            using var verified=await new S1ReleaseInstaller(platform.BaseUri).Install(operation!.Token,InstallProgress());
            bridge=new(platform,Update); await bridge.StartVerified(verified);status.Text="Игра запущена. Выбор мира находится в её главном меню.";
        });
        install.Click+=async (_,_)=>await Run(async ()=> {
            if(bridge?.Running==true)throw new InvalidOperationException("Завершите игру перед установкой обновления");
            using var verified=await new S1ReleaseInstaller(platform.BaseUri).Install(operation!.Token,InstallProgress());
            status.Text="Подписанная игра установлена и проверена";
        });
        cancel.Click+=(_,_)=>operation?.Cancel();
        development.Click+=async (_,_)=>await Run(async ()=> {
            if(bridge?.Running==true)throw new InvalidOperationException("Игра уже работает");
            if(bridge is not null)await bridge.DisposeAsync();
            bridge=new(platform,Update);await bridge.Start(Environment.GetEnvironmentVariable("DEVGAME_CLIENT_EXECUTABLE") ?? "");status.Text="Development: запущен непроверенный файл";
        });
        stop.Click+=async (_,_)=>await Run(async ()=> {if(bridge is not null) await bridge.Stop();status.Text="Игра завершена";});
        logout.Click+=async (_,_)=>await Run(async ()=> {if(bridge?.Running==true) throw new InvalidOperationException("Сначала завершите игру");await platform.Logout();status.Text="Вы вышли";});
        snapshots.Click+=async (_,_)=>await Run(async ()=> {
            if(platform.Access is null)throw new InvalidOperationException("Сначала войдите в аккаунт");
            await new S1SnapshotsWindow(platform).ShowDialog(this);
        });
        replace.Click+=async (_,_)=>await Run(async ()=> {
            var current=await platform.Current();
            if(current is null || current.State=="stopped" || current.ExpiresAt<=DateTime.UtcNow) {status.Text="Активной игровой сессии нет";return;}
            var dialog=new Window {Title="Завершить прежнюю сессию?",Width=520,Height=240,CanResize=false,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var yes=new Button {Content="Завершить прежнее управление"};var no=new Button {Content="Отмена"};
            yes.Click+=(_,_)=>dialog.Close(true);no.Click+=(_,_)=>dialog.Close(false);
            dialog.Content=new StackPanel {Margin=new Thickness(24),Spacing=18,Children={new TextBlock {Text=$"Сервер: {current.ServerId}\nПрежний клиент потеряет управление. Новый вход будет доступен после подтверждения остановки или истечения lease до {current.ExpiresAt.ToLocalTime():HH:mm:ss}.",TextWrapping=TextWrapping.Wrap},yes,no}};
            if(!await dialog.ShowDialog<bool>(this))return;
            await platform.Revoke(current);status.Text="Отзыв запрошен. После прекращения старого управления повторите выбор мира в игре.";
        });
        Content=new ScrollViewer { Content=new StackPanel {Margin=new Thickness(40),Spacing=16,Children={
            new TextBlock {Text="DEVGAME",FontSize=16,LetterSpacing=5,Foreground=Brushes.LightSteelBlue},
            new TextBlock {Text="Мир, транспорт и сообщество",FontSize=30},
            login,email,password,
            new StackPanel {Orientation=Orientation.Horizontal,Spacing=12,Children={enter,register}},status,install,cancel,launch,development,
            new StackPanel {Orientation=Orientation.Horizontal,Spacing=12,Children={stop,logout}},
            replace,snapshots,
            new TextBlock {Text="Локальная тестовая сборка. Восстановление аккаунта ещё не подключено. Копии персонажей доступны только для просмотра.",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightGray,FontSize=13}
        }}};
        Closing+=async (_,e)=> {
            if(allowClose)return;e.Cancel=true;if(busy)return;
            if(bridge?.Running==true && !await ConfirmClose())return;
            busy=true;
            try {if(bridge is not null)await bridge.DisposeAsync();platform.Dispose();allowClose=true;Close();}
            finally {busy=false;}
        };
    }
    private Task<bool> ConfirmClose()
    {
        var dialog=new Window {Title="Завершить игру?",Width=440,Height=190,CanResize=false,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var yes=new Button {Content="Завершить игру и закрыть"};var no=new Button {Content="Отмена"};
        yes.Click+=(_,_)=>dialog.Close(true);no.Click+=(_,_)=>dialog.Close(false);
        dialog.Content=new StackPanel {Margin=new Thickness(24),Spacing=20,Children={new TextBlock {Text="Игра будет корректно завершена.",TextWrapping=TextWrapping.Wrap},new StackPanel {Orientation=Orientation.Horizontal,Spacing=12,Children={yes,no}}}};
        return dialog.ShowDialog<bool>(this);
    }
}
