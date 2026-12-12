using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace DevGame.Launcher;

public sealed class S1SnapshotsWindow : Window
{
    private readonly S1PlatformClient platform;
    private readonly StackPanel rows=new() {Spacing=20};
    private readonly Button refresh=new() {Content="Обновить копии",MinHeight=40};
    public S1SnapshotsWindow(S1PlatformClient platform)
    {
        this.platform=platform;
        Title="DevGame · мои персонажи";Width=680;Height=620;MinWidth=540;MinHeight=400;
        Background=new SolidColorBrush(Color.Parse("#111820"));Foreground=Brushes.White;
        Content=new ScrollViewer {Content=new StackPanel {Margin=new Thickness(32),Spacing=20,Children={
            new TextBlock {Text="Мои персонажи",FontSize=28},
            new TextBlock {Text="Последние серверные копии для просмотра. Изменения персонажа выполняются в игре.",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightGray},refresh,rows
        }}};
        Opened+=async (_,_)=>await Reload();refresh.Click+=async (_,_)=>await Reload();
    }
    private async Task Reload()
    {
        refresh.IsEnabled=false;rows.Children.Clear();
        try {
            var snapshots=await platform.Snapshots();
            S1Catalog? catalog=null;
            try {catalog=await platform.Catalog();}
            catch(Exception e) when(e is HttpRequestException or InvalidOperationException or TaskCanceledException) { }
            if(snapshots.Snapshots.Length==0)rows.Children.Add(Text("Состояние ещё не получено"));
            foreach(var snapshot in snapshots.Snapshots) {
                var server=catalog?.Servers.FirstOrDefault(s=>s.ServerId==snapshot.ServerId);
                var availability=server?.AvailabilityStatus switch {
                    "offline"=>"Мир недоступен. Показана последняя сохранённая копия.",
                    "online" when server.Available=>"Мир доступен. Ниже — сохранённая копия на указанную дату.",
                    _=>"Доступность мира не подтверждена. Телеметрия недоступна; показана последняя сохранённая копия."
                };
                var view=snapshot.View;
                rows.Children.Add(new Border {BorderBrush=Brushes.SlateGray,BorderThickness=new Thickness(1),Padding=new Thickness(18),Child=new StackPanel {Spacing=9,Children={
                    new TextBlock {Text=server?.Name ?? snapshot.ServerId,FontSize=22},
                    Text($"Копия: {snapshot.CapturedAt.ToLocalTime():dd.MM.yyyy HH:mm:ss zzz} · revision {snapshot.Revision}"),
                    Text(availability),
                    Text($"Здоровье: {view.Health:0.#} / 100\nДеньги: {view.Money}\nПатроны: {view.Ammunition}\nЗадание: {view.Quest}"),
                    Text(view.ViewVersion==2 ? $"Состояние: {Life(view.LifeState)}\nГолод: {view.Hunger:0.#} · Жажда: {view.Thirst:0.#}\nВыносливость: {view.Stamina:0.#} · Кровь: {view.BloodMl:0.#} мл\nВ руках: {(Hands(view.EquippedHandsTemplate))}\nВес: {view.CarriedWeightKg:0.##} кг · Уровень: {view.Level}\nТайник: {(view.StashTaken==true?"найден":"не найден")}" : "Физиология S2 ещё не получена"),
                    Text($"Винтовка: {Item(view.RifleId)}\nДетектор: {Item(view.DetectorId)}\nАртефакт: {Item(view.ArtifactId)}"),
                    Text($"Персонаж: {snapshot.CharacterId}")
                }}});
            }
        }
        catch(Exception e) when(e is HttpRequestException or InvalidOperationException or TaskCanceledException) {rows.Children.Add(Text("Не удалось получить копии. Проверьте связь и вход в аккаунт; повторите обновление."));}
        finally {refresh.IsEnabled=true;}
    }
    private static string Life(string? state)=>state switch {"conscious"=>"в сознании","unconscious"=>"без сознания","dead"=>"мёртв",_=>"нет данных"};
    private static string Hands(string? key)=>key switch {"Food"=>"еда","Water"=>"вода","Bandage"=>"бинт","Medkit"=>"аптечка","Rifle"=>"винтовка","Detector"=>"детектор","RepairKit"=>"ремкомплект","Saline"=>"физраствор","Splint"=>"шина","Painkiller"=>"обезболивающее","Antiseptic"=>"антисептик","Enterosorbent"=>"энтеросорбент","Antibiotic"=>"антибиотик","Sedative"=>"успокоительное","Cloth"=>"ткань","ScrapMetal"=>"металлолом","None"=>"пусто",_=>"нет данных"};
    private static string Item(Guid? id)=>id?.ToString() ?? "нет";
    private static TextBlock Text(string text)=>new() {Text=text,TextWrapping=TextWrapping.Wrap};
}
