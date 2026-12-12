using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace DevGame.S1.Zone
{
    public sealed class ZonePartDefinition
    {
        public string Key { get; }
        public S1ItemTemplate Template { get; }
        public string Name { get; }
        public int UnitGrams { get; }
        public int StackLimit { get; }
        internal ZonePartDefinition(string key,S1ItemTemplate template,string name,int grams,int stack)
        { Key=key;Template=template;Name=name;UnitGrams=grams;StackLimit=stack; }
    }

    // S4 extension первого сервера. Новые byte IDs 64..79 заданы integration.patch;
    // значения 1..32, формат item/GUID/character/corpse snapshot не меняются.
    // Вес и stack — авторский S4 profile. Цены, NPC stock и задания здесь не создаются.
    public static class ZonePartCatalog
    {
        public const int ContentRevision=1;
        static readonly ReadOnlyCollection<ZonePartDefinition> all=Array.AsReadOnly(new[] {
            D("part.dog-tail",S1ItemTemplate.ZoneDogTail,"Хвост слепого пса",300,5),
            D("part.flesh-eye",S1ItemTemplate.ZoneFleshEye,"Глаз плоти",120,5),
            D("part.boar-tusk",S1ItemTemplate.ZoneBoarTusk,"Клык кабана",450,5),
            D("part.tushkano-hide",S1ItemTemplate.ZoneTushkanoHide,"Шкурка тушкана",80,5),
            D("part.rat-gland",S1ItemTemplate.ZoneRatGland,"Железа крысы",30,5),
            D("part.snork-foot",S1ItemTemplate.ZoneSnorkFoot,"Стопа снорка",600,5),
            D("part.bloodsucker-gland",S1ItemTemplate.ZoneBloodsuckerGland,"Железа кровососа",180,5),
            D("part.psy-dog-fang",S1ItemTemplate.ZonePsyDogFang,"Клык пси-пса",120,5),
            D("part.bayun-ear",S1ItemTemplate.ZoneBayunEar,"Ухо кота-баюна",100,5),
            D("part.elk-antler",S1ItemTemplate.ZoneElkAntler,"Рог мутанта-лося",2200,1),
            D("part.zombie-tissue",S1ItemTemplate.ZoneZombifiedTissue,"Образец ткани зомбированного",80,5),
            D("part.burer-hand",S1ItemTemplate.ZoneBurerHand,"Кисть бюрера",350,5),
            D("part.controller-cortex",S1ItemTemplate.ZoneControllerCortex,"Нервная ткань контроллера",450,5),
            D("part.poltergeist-core",S1ItemTemplate.ZonePoltergeistCore,"Ядро полтергейста",800,2),
            D("part.chimera-claw",S1ItemTemplate.ZoneChimeraClaw,"Коготь химеры",500,5),
            D("part.giant-tissue",S1ItemTemplate.ZoneGiantTissue,"Образец ткани псевдогиганта",1500,1)
        });
        static readonly Dictionary<S1ItemTemplate,ZonePartDefinition> byTemplate=all.ToDictionary(x=>x.Template);
        static readonly ReadOnlyDictionary<string,S1ItemTemplate> registered=new ReadOnlyDictionary<string,S1ItemTemplate>(all.ToDictionary(x=>x.Key,x=>x.Template,StringComparer.Ordinal));
        static ZonePartDefinition D(string key,S1ItemTemplate template,string name,int grams,int stack) => new ZonePartDefinition(key,template,name,grams,stack);
        public static IReadOnlyList<ZonePartDefinition> All => all;
        public static IReadOnlyDictionary<string,S1ItemTemplate> RegisteredParts => registered;
        public static bool IsPart(S1ItemTemplate template) => byTemplate.ContainsKey(template);
        public static bool TryGet(S1ItemTemplate template,out ZonePartDefinition definition) => byTemplate.TryGetValue(template,out definition);
        public static bool TryResolve(string key,out S1ItemTemplate template) => registered.TryGetValue(key,out template);
    }
}
