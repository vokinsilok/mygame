using System;
using System.Collections.Generic;
using System.Linq;

namespace DevGame.S1
{
    // Авторское наполнение существующего quest DSL, не вторая система прогресса.
    public static class S4QuestCatalog
    {
        const string Trader = S3ProgressRules.TraderNpcId, Registrar = S3ProgressRules.RegistrarNpcId;
        static string Story(int number) => "zone-s4-story-" + number.ToString("00", System.Globalization.CultureInfo.InvariantCulture);

        public static IReadOnlyList<S3QuestDefinition> Definitions()
        {
            var result = new List<S3QuestDefinition>
            {
                Personal(1,"Первый запас","Заставе нужны материалы для повседневной работы.",Trader,
                    Submit("cloth","Передайте2единицы ткани",S1ItemTemplate.Cloth,2)),
                Personal(2,"Вода для смены","Подготовьте питьевой запас для следующего дежурства.",Trader,
                    Submit("water","Передайте2бутылки воды",S1ItemTemplate.Water,2)),
                Personal(3,"Паёк в дорогу","Соберите продовольствие для уходящей группы.",Trader,
                    Submit("food","Передайте3порции еды",S1ItemTemplate.Food,3)),
                Personal(4,"Медицинский резерв","Пополните запас простых перевязочных средств.",Registrar,
                    Submit("bandage","Передайте4бинта",S1ItemTemplate.Bandage,4)),
                Personal(5,"Застава готова","Завершите поставку для мастерской и медпункта.",Registrar,
                    Submit("metal","Передайте5единиц металла",S1ItemTemplate.Metal,5),Submit("medkit","Передайте1аптечку",S1ItemTemplate.Medkit,1)),
                Personal(6,"Свои руки","Начните самостоятельно добывать ресурсы для вылазок.",Registrar,
                    Act("gather","Добудьте4единицы ресурсов",S3ProgressEventKind.Gather,4)),
                Personal(7,"Первая перевязка","Изготовьте расходники вместо покупки готовых.",Registrar,
                    Act("craft","Изготовьте3бинта",S3ProgressEventKind.Craft,3,S1ItemTemplate.Bandage,"craft")),
                Personal(8,"Собранная аптечка","Освойте изготовление полевой медицины.",Registrar,
                    Act("craft","Изготовьте1аптечку",S3ProgressEventKind.Craft,1,S1ItemTemplate.Medkit,"craft")),
                Personal(9,"Рабочее состояние","Верните изношенному снаряжению часть прочности.",Registrar,
                    Act("repair","Восстановите суммарно20единиц прочности",S3ProgressEventKind.Repair,20)),
                Personal(10,"Чистое питание","Подготовьте найденную заражённую еду или воду к использованию.",Registrar,
                    Act("process","Успешно обработайте2порции еды или воды",S3ProgressEventKind.Craft,2,0,"process-nutrition")),
                Personal(11,"Перевязочный навык","Помогайте себе и другим в реальных медицинских ситуациях.",Registrar,
                    Act("heal","Выполните3результативных лечения",S3ProgressEventKind.Heal,3)),
                Personal(12,"Счёт на секунды","Остановите настоящую кровопотерю.",Registrar,
                    Act("bleeding","Остановите2кровотечения",S3ProgressEventKind.StopBleeding,2)),
                Personal(13,"Вернуть в строй","Спасите живого персонажа без сознания.",Registrar,
                    Act("rescue","Успешно верните1персонажа в сознание",S3ProgressEventKind.Rescue,1)),
                Personal(14,"Полевая смена","Повторите разные виды помощи, пополняя опыт медика.",Registrar,
                    Act("heal","Выполните5результативных лечений",S3ProgressEventKind.Heal,5),Act("rescue","Спасите1персонажа",S3ProgressEventKind.Rescue,1)),
                Personal(15,"Запас для спасателей","Передайте инструменты следующей медицинской смене.",Registrar,
                    Submit("saline","Передайте2пакета физраствора",S1ItemTemplate.Saline,2),Submit("splint","Передайте2шины",S1ItemTemplate.Splint,2)),
                Personal(16,"Торговый маршрут","Проведите реальные сделки с торговцем.",Trader,
                    Act("trade","Завершите3торговые сделки",S3ProgressEventKind.Trade,3)),
                Personal(17,"Хозяйственный запас","Поставьте прочные материалы для хозяйства.",Trader,
                    Submit("metal","Передайте8единиц металла в состоянии≥20",S1ItemTemplate.Metal,8),Submit("cloth","Передайте4единицы ткани",S1ItemTemplate.Cloth,4)),
                Personal(18,"Подготовка стрелка","Добудьте боевые расходники для караула.",Trader,
                    Submit("ammo","Передайте30совместимых патронов начального калибра",S1ItemTemplate.Ammo,30)),
                Personal(19,"Под огнём","Примените оружие в настоящем бою; учитываются подтверждённые повреждения.",Registrar,
                    Act("combat","Выполните5результативных боевых попаданий",S3ProgressEventKind.Combat,5)),
                Personal(20,"Самостоятельная вылазка","Совместите добычу, подготовку и торговлю.",Trader,
                    Act("gather","Добудьте6единиц ресурсов",S3ProgressEventKind.Gather,6),Act("craft","Изготовьте2предмета",S3ProgressEventKind.Craft,2),Act("trade","Завершите2сделки",S3ProgressEventKind.Trade,2))
            };
            result.Add(Repeat("cloth","Расходная ткань",Trader,Submit("cloth","Передайте3единицы ткани",S1ItemTemplate.Cloth,3)));
            result.Add(Repeat("metal","Ремонтный металл",Trader,Submit("metal","Передайте5единиц металла",S1ItemTemplate.Metal,5)));
            result.Add(Repeat("water","Питьевой резерв",Trader,Submit("water","Передайте2бутылки воды",S1ItemTemplate.Water,2)));
            result.Add(Repeat("food","Сухой паёк",Trader,Submit("food","Передайте3порции еды",S1ItemTemplate.Food,3)));
            result.Add(Repeat("medicine","Перевязочная смена",Registrar,Submit("bandage","Передайте4бинта",S1ItemTemplate.Bandage,4)));
            result.Add(Repeat("gather","Заказ сборщику",Registrar,Act("gather","Добудьте8единиц ресурсов",S3ProgressEventKind.Gather,8)));
            result.Add(Repeat("craft","Заказ мастерской",Registrar,Act("craft","Изготовьте5предметов",S3ProgressEventKind.Craft,5)));
            result.Add(Repeat("repair","Исправное снаряжение",Registrar,Act("repair","Восстановите30единиц прочности",S3ProgressEventKind.Repair,30)));
            result.Add(Repeat("aid","Дежурство медика",Registrar,Act("heal","Выполните5результативных лечений",S3ProgressEventKind.Heal,5)));
            result.Add(Repeat("trade","Работа на рынке",Trader,Act("trade","Завершите5сделок",S3ProgressEventKind.Trade,5)));
            result.Add(Group("supplies","Общая поставка",Trader,Submit("cloth","Передайте10единиц ткани",S1ItemTemplate.Cloth,10),Submit("metal","Передайте15единиц металла",S1ItemTemplate.Metal,15)));
            result.Add(Group("medicine","Медицинская группа",Registrar,Act("heal","Выполните10результативных лечений",S3ProgressEventKind.Heal,10),Act("rescue","Выполните2спасения",S3ProgressEventKind.Rescue,2)));
            result.Add(Group("workshop","Ремонтная бригада",Registrar,Act("repair","Восстановите100единиц прочности",S3ProgressEventKind.Repair,100),Act("craft","Изготовьте10предметов",S3ProgressEventKind.Craft,10)));
            result.Add(Group("field","Подготовка общей вылазки",Trader,Act("gather","Добудьте20единиц ресурсов",S3ProgressEventKind.Gather,20),Submit("food","Передайте6порций еды",S1ItemTemplate.Food,6),Submit("water","Передайте4бутылки воды",S1ItemTemplate.Water,4)));
            result.Add(Group("guard","Дежурный караул",Registrar,Act("combat","Выполните20результативных боевых попаданий",S3ProgressEventKind.Combat,20),Submit("bandage","Передайте6бинтов",S1ItemTemplate.Bandage,6)));
            return result;
        }

        // Вызывать только на общем proposed realm. Не перезаписывает настройки администратора/состояние старых runs.
        public static int AddMissing(S3ProgressState proposed)
        {
            if (proposed == null || proposed.ServerId == Guid.Empty) throw new ArgumentException("S4_QUEST_WORLD");
            var catalog = S3ProgressRules.PreparedDefinitions(proposed).Select(d => d.Copy()).ToList();
            var ids = new HashSet<string>(catalog.Select(d => d.Id), StringComparer.Ordinal); int added = 0;
            foreach (var definition in Definitions()) if (ids.Add(definition.Id)) { catalog.Add(definition.Copy()); added++; }
            if (added != 0) proposed.Definitions = catalog; return added;
        }

        static S3QuestDefinition Personal(int number, string title, string description, string giver, params S3QuestObjective[] objectives)
        {
            var result = Make(Story(number), title, description, giver, false, false, objectives);
            if (number != 1) result.PreviousQuestIds.Add(Story(number == 6 || number == 11 || number == 16 ? 1 : number - 1));
            result.Reward.Money = 150 + number * 20; result.Reward.GeneralXp = 75 + number * 5;
            return result;
        }
        static S3QuestDefinition Repeat(string id, string title, string giver, params S3QuestObjective[] objectives)
        {
            var result = Make("zone-s4-repeat-" + id, title, "Повторяемое поручение. Подтверждённый результат учитывается после принятия задания.", giver, true, false, objectives);
            result.PreviousQuestIds.Add(Story(1)); return result;
        }
        static S3QuestDefinition Group(string id, string title, string giver, params S3QuestObjective[] objectives) =>
            Make("zone-s4-group-" + id, title, "Общее поручение объединению: вклад подходящих участников складывается, личные награды определяются действующими условиями участия.", giver, true, true, objectives);
        static S3QuestDefinition Make(string id, string title, string description, string giver, bool repeatable, bool group, S3QuestObjective[] objectives) =>
            new S3QuestDefinition { Id = id, Title = title, Description = description, GiverNpcId = giver, Repeatable = repeatable,
                Scope = group ? S3QuestScope.Group : S3QuestScope.Personal, FailOnDeath = false, Objectives = objectives.ToList(),
                Reward = new S3QuestReward { Money = group ? 500 : 150, GeneralXp = group ? 250 : 100,
                    Reputation = new List<S3ReputationAward> { new S3ReputationAward { NpcId = giver, Amount = group ? 15 : 5 } },
                    Items = new List<S3RewardItem> { new S3RewardItem { Id = "bandage", Template = S1ItemTemplate.Bandage, Quantity = group ? 2 : 1 } } } };
        static S3QuestObjective Submit(string id, string description, S1ItemTemplate template, int quantity) =>
            new S3QuestObjective { Id = id, Description = description, Kind = S3QuestObjectiveKind.SubmitItem, ItemTemplate = template,
                Required = quantity, MinimumCondition = 20, LocationId = "zastava-services", MapMark = S3QuestMapMark.Point };
        static S3QuestObjective Act(string id, string description, S3ProgressEventKind kind, int quantity, S1ItemTemplate template = 0, string action = null) =>
            new S3QuestObjective { Id = id, Description = description, Kind = S3QuestObjectiveKind.ServerAction, EventKind = kind,
                ItemTemplate = template, Required = quantity, Action = action, MapMark = S3QuestMapMark.None };
    }
}
