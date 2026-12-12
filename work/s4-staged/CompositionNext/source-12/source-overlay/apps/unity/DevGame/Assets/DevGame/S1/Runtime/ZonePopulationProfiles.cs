using System;
using System.Collections.Generic;
using DevGame.World.Population;

namespace DevGame.S1.Zone
{
    // Роли каноничны (ZON-001). Числа ниже — авторский исходный профиль S4, не новая редакция BAL-1.
    public static class ZonePopulationProfiles
    {
        public static IReadOnlyDictionary<string,PopulationProfile> Create()
        {
            var p=new Dictionary<string,PopulationProfile>(StringComparer.Ordinal);
            Add(p,"blind-dog",PopulationTraits.Pack|PopulationTraits.Flank,1,90,5.4f,.4f,.9f,32,38,130,.3f,2,"part.dog-tail",18,
                A(PopulationAttackKind.Bite,1.8f,18,.6f,.2f,.9f));
            Add(p,"flesh",PopulationTraits.Herd,2,140,3.3f,.65f,1.1f,22,28,75,.65f,4,"part.flesh-eye",26,
                A(PopulationAttackKind.Swipe,1.8f,20,.8f,.25f,1.4f));
            Add(p,"boar",PopulationTraits.Herd,2,230,4.8f,.65f,1.2f,30,32,120,.2f,5,"part.boar-tusk",32,
                A(PopulationAttackKind.Charge,12,38,1.2f,1.2f,2.1f,10,.7f,4),A(PopulationAttackKind.Swipe,2.1f,24,.8f,.2f,1.2f));
            Add(p,"tushkano",PopulationTraits.Pack|PopulationTraits.SmallSwarm,3,24,5.3f,.16f,.3f,20,24,65,.45f,0,"part.tushkano-hide",9,
                A(PopulationAttackKind.Bite,.9f,6,.4f,.15f,.7f));
            Add(p,"rat",PopulationTraits.Pack|PopulationTraits.SmallSwarm,3,14,4.2f,.12f,.2f,16,22,45,.7f,0,"part.rat-gland",8,
                A(PopulationAttackKind.Bite,.7f,4,.35f,.12f,.9f));
            Add(p,"snork",PopulationTraits.None,4,180,4.5f,.4f,1.1f,36,32,150,.15f,1,"part.snork-foot",24,
                A(PopulationAttackKind.Pounce,10,32,1,.85f,1.7f,12,.55f,3),A(PopulationAttackKind.Swipe,1.9f,20,.65f,.2f,.9f));
            Add(p,"bloodsucker",PopulationTraits.Camouflage|PopulationTraits.Flank,4,300,5.8f,.45f,1.9f,38,38,170,.2f,2,"part.bloodsucker-gland",35,
                A(PopulationAttackKind.Swipe,2.2f,38,.9f,.25f,1.6f));
            Add(p,"psy-dog",PopulationTraits.Pack|PopulationTraits.Flank|PopulationTraits.Decoys,1,180,5.4f,.45f,1.1f,40,38,150,.25f,2,"part.psy-dog-fang",25,
                A(PopulationAttackKind.Disorient,16,0,1.6f,.25f,6,psi:8,disorient:2),A(PopulationAttackKind.Bite,1.9f,24,.6f,.2f,1));
            Add(p,"bayun",PopulationTraits.Flank,4,160,5.8f,.35f,.8f,38,38,140,.35f,1,"part.bayun-ear",22,
                A(PopulationAttackKind.Disorient,22,0,2,.25f,7,psi:10,disorient:3),A(PopulationAttackKind.Pounce,8,22,.9f,.75f,1.5f,11,.4f,2.5f));
            Add(p,"horned-elk",PopulationTraits.Herd,2,440,5.7f,.8f,2.5f,38,42,180,.25f,8,"part.elk-antler",44,
                A(PopulationAttackKind.Charge,18,60,1.7f,1.4f,3,13,1.1f,6),A(PopulationAttackKind.Swipe,2.8f,35,1,.3f,1.8f));
            Add(p,"zombified-stalker",PopulationTraits.None,5,220,1.6f,.4f,1.8f,42,30,100,0,0,"part.zombie-tissue",25,
                new[]{A(PopulationAttackKind.Shot,35,24,1.8f,.15f,2.7f,minimumRange:5,penetration:18),A(PopulationAttackKind.Swipe,1.8f,18,1,.2f,1.4f)},18);
            Add(p,"burer",PopulationTraits.Cover,6,380,2.5f,.55f,1.3f,36,30,120,.2f,0,"part.burer-hand",35,
                A(PopulationAttackKind.Throw,24,35,1.8f,1.4f,3.8f,18,.35f,5),A(PopulationAttackKind.Swipe,2.2f,25,.9f,.25f,1.5f));
            Add(p,"controller",PopulationTraits.Cover,6,400,2,0.5f,1.9f,45,35,140,.12f,0,"part.controller-cortex",42,
                A(PopulationAttackKind.Disorient,30,8,2.4f,.3f,6,psi:18,disorient:4),A(PopulationAttackKind.Swipe,2.2f,24,1,.2f,1.7f));
            Add(p,"poltergeist",PopulationTraits.Cover|PopulationTraits.Hover,6,280,3.5f,.6f,1.2f,36,32,125,.2f,0,"part.poltergeist-core",36,
                A(PopulationAttackKind.Throw,28,32,2,1.5f,3,19,.4f,4));
            Add(p,"chimera",PopulationTraits.Flank,7,700,6.2f,.8f,1.7f,45,40,200,.1f,5,"part.chimera-claw",52,
                A(PopulationAttackKind.Pounce,16,65,1.6f,1,2.8f,16,.9f,4),A(PopulationAttackKind.Swipe,2.8f,42,.9f,.3f,1.4f));
            Add(p,"pseudogiant",PopulationTraits.None,7,1500,2.8f,1.25f,3,42,45,170,0,10,"part.giant-tissue",65,
                A(PopulationAttackKind.Stomp,8,50,2.5f,.4f,4,radius:8),A(PopulationAttackKind.Swipe,3.3f,60,1.6f,.3f,2.3f));
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,PopulationProfile>(p);
        }
        static PopulationAttackProfile A(PopulationAttackKind k,float reach,float damage,float windup,float commit,float recovery,
            float speed=0,float radius=.5f,float minimumRange=0,float penetration=0,float psi=0,float disorient=0)
            => new PopulationAttackProfile(k,reach,damage,windup,commit,recovery,speed,radius,minimumRange,penetration,psi,disorient);
        static void Add(Dictionary<string,PopulationProfile> p,string key,PopulationTraits t,int faction,float hp,float speed,float radius,float height,
            float sight,float hearing,float leash,float fear,int meat,string part,float carving,params PopulationAttackProfile[] attacks)
            => Add(p,key,t,faction,hp,speed,radius,height,sight,hearing,leash,fear,meat,part,carving,attacks,0);
        static void Add(Dictionary<string,PopulationProfile> p,string key,PopulationTraits t,int faction,float hp,float speed,float radius,float height,
            float sight,float hearing,float leash,float fear,int meat,string part,float carving,PopulationAttackProfile[] attacks,int ammo)
            => p.Add(key,new PopulationProfile(key,t,faction,hp,speed,radius,height,sight,hearing,leash,fear,meat,part,carving,attacks,ammo));
    }
}
