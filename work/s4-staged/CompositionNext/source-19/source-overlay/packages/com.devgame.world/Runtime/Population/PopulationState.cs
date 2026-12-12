using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

// Нейтральная модель мира. В этом файле нет типов Zone, Unity, аккаунтов или инвентаря.
namespace DevGame.World.Population
{
    [Serializable]
    public struct PopulationPoint
    {
        public float X, Y, Z;
        public PopulationPoint(float x, float y, float z) { X = x; Y = y; Z = z; }
        public static PopulationPoint operator +(PopulationPoint a, PopulationPoint b) => new PopulationPoint(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        public static PopulationPoint operator -(PopulationPoint a, PopulationPoint b) => new PopulationPoint(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        public static PopulationPoint operator *(PopulationPoint a, float s) => new PopulationPoint(a.X*s,a.Y*s,a.Z*s);
        public float Length => (float)Math.Sqrt(X*X+Y*Y+Z*Z);
        public PopulationPoint Flat => new PopulationPoint(X,0,Z);
        public PopulationPoint Normal => Length > .0001f ? this*(1/Length) : new PopulationPoint(0,0,1);
        public static float Distance(PopulationPoint a, PopulationPoint b) => (a-b).Length;
        public static float Dot(PopulationPoint a, PopulationPoint b) => a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    }

    public enum PopulationBehaviour : byte { Rest, Roam, Search, Chase, Flank, Fear, Return, Attack, Dead }
    public enum PopulationAttackStage : byte { None, Windup, Commit, Recovery }
    public enum PopulationAttackKind : byte { Bite, Charge, Pounce, Swipe, Disorient, Throw, Stomp, Shot }
    [Flags]
    public enum PopulationTraits { None=0, Pack=1, Herd=2, SmallSwarm=4, Flank=8, Camouflage=16, Decoys=32, Cover=64, Hover=128 }

    public sealed class PopulationAttackProfile
    {
        public PopulationAttackKind Kind { get; }
        public float Reach { get; }
        public float MinimumRange { get; }
        public float Damage { get; }
        public float Windup { get; }
        public float CommitSeconds { get; }
        public float Recovery { get; }
        public float Speed { get; }
        public float Radius { get; }
        public float Penetration { get; }
        public float Psi { get; }
        public float DisorientationSeconds { get; }
        public PopulationAttackProfile(PopulationAttackKind kind,float reach,float damage,float windup,float commit,float recovery,
            float speed=0,float radius=.5f,float minimumRange=0,float penetration=0,float psi=0,float disorientation=0)
        { Kind=kind;Reach=reach;Damage=damage;Windup=windup;CommitSeconds=commit;Recovery=recovery;Speed=speed;Radius=radius;MinimumRange=minimumRange;Penetration=penetration;Psi=psi;DisorientationSeconds=disorientation; }
    }

    public sealed class PopulationProfile
    {
        public string Key { get; }
        public PopulationTraits Traits { get; }
        public int Faction { get; }
        public float Health { get; }
        public float Speed { get; }
        public float Radius { get; }
        public float Height { get; }
        public float SenseRange { get; }
        public float HearingRange { get; }
        public float Leash { get; }
        public float FearThreshold { get; }
        public int InitialAmmo { get; }
        public int Meat { get; }
        public string PartKey { get; }
        public float CarvingSeconds { get; }
        public IReadOnlyList<PopulationAttackProfile> Attacks { get; }
        public PopulationProfile(string key,PopulationTraits traits,int faction,float health,float speed,float radius,float height,
            float sense,float hearing,float leash,float fear,int meat,string part,float carving,PopulationAttackProfile[] attacks,int ammo=0)
        { Key=key;Traits=traits;Faction=faction;Health=health;Speed=speed;Radius=radius;Height=height;SenseRange=sense;HearingRange=hearing;Leash=leash;FearThreshold=fear;Meat=meat;PartKey=part;CarvingSeconds=carving;Attacks=Array.AsReadOnly(attacks);InitialAmmo=ammo; }
        public bool Has(PopulationTraits trait) => (Traits&trait)!=0;
    }

    [Serializable]
    public sealed class PopulationDen
    {
        public Guid Id;
        public string Profile;
        public PopulationPoint Position;
        public List<PopulationPoint> Migration = new List<PopulationPoint>();
        public int MigrationIndex, Capacity;
        public long BirthSequence;
        public double NextRefillAt, NextMigrationAt;
        public PopulationDen Copy() { var n=(PopulationDen)MemberwiseClone();n.Migration=new List<PopulationPoint>(Migration);return n; }
    }

    [Serializable]
    public sealed class PopulationAttack
    {
        public Guid Id, Target, Prop;
        public long Sequence;
        public int Slot;
        public PopulationAttackStage Stage;
        public double Due;
        public PopulationPoint Origin, Aim, Heading, PropOrigin;
        public float Travelled;
        public bool Released;
        public List<Guid> HitBodies = new List<Guid>();
        public PopulationAttack Copy() { var n=(PopulationAttack)MemberwiseClone();n.HitBodies=new List<Guid>(HitBodies);return n; }
    }

    [Serializable]
    public sealed class PopulationCarving
    {
        public Guid Operation, Actor, Body, Session, Tool;
        public PopulationPoint StartedAt;
        public ulong InjuryRevision;
        public float Progress;
        public bool Ready;
        public PopulationCarving Copy() => (PopulationCarving)MemberwiseClone();
    }

    [Serializable]
    public sealed class PopulationCarcass
    {
        public Guid Id;
        public int Remaining = 1; // Общий неделимый выход: весь набор выдаётся только одной транзакцией.
        public double ExpireAt;
        public PopulationCarving Carving;
        public PopulationCarcass Copy() { var n=(PopulationCarcass)MemberwiseClone();n.Carving=Carving?.Copy();return n; }
    }

    [Serializable]
    public sealed class PopulationAgent
    {
        public Guid Id, Den, Pack, Target;
        public string Profile;
        public PopulationPoint Position, LastSeen, Direction;
        public float Health, Fear;
        public int Ammo;
        public long BirthSequence, AttackSequence;
        public double NextDecisionAt, LastSeenAt, FearUntil, CamouflageUntil, DecoysUntil, DeadAt;
        public PopulationBehaviour Behaviour;
        public PopulationAttack Attack;
        public PopulationCarcass Carcass;
        // Проекция transient: после load всегда false; смерти и roster при этом не меняются.
        [NonSerialized] public bool Materialized;
        public PopulationAgent Copy() { var n=(PopulationAgent)MemberwiseClone();n.Attack=Attack?.Copy();n.Carcass=Carcass?.Copy();return n; }
    }

    [Serializable]
    public sealed class PopulationImpact
    {
        public Guid Operation, Attack, Attacker, VictimBody;
        public string Profile;
        public int Slot;
        public long AttackSequence;
        public PopulationPoint Origin, Contact;
        public PopulationImpact Copy() => (PopulationImpact)MemberwiseClone();
    }

    [Serializable]
    public sealed class PopulationBodyEffect
    {
        public Guid Body, SourceOperation;
        public double ExpiresAt;
        public float Intensity;
        public PopulationBodyEffect Copy() => (PopulationBodyEffect)MemberwiseClone();
    }

    [Serializable]
    public sealed class PopulationState
    {
        public const int Format = 1;
        public Guid World;
        public string ProfileSignature;
        public long Revision;
        public double WorkingSeconds, NextCoarseAt;
        public List<PopulationDen> Dens = new List<PopulationDen>();
        public List<PopulationAgent> Agents = new List<PopulationAgent>();
        public List<PopulationImpact> PendingImpacts = new List<PopulationImpact>();
        public List<PopulationBodyEffect> BodyEffects = new List<PopulationBodyEffect>();
        public PopulationState Copy() => new PopulationState { World=World,ProfileSignature=ProfileSignature,Revision=Revision,WorkingSeconds=WorkingSeconds,NextCoarseAt=NextCoarseAt,
            Dens=Dens.Select(x=>x.Copy()).ToList(),Agents=Agents.Select(x=>x.Copy()).ToList(),PendingImpacts=PendingImpacts.Select(x=>x.Copy()).ToList(),BodyEffects=BodyEffects.Select(x=>x.Copy()).ToList() };
    }

    // Все значения передаёт dedicated из server-owned тела/authority, никогда из RPC damage.
    public sealed class PopulationTarget
    {
        public Guid Body, PopulationAgent;
        public PopulationPoint Position, Forward;
        public int Faction;
        public bool Alive, Attackable, Noisy;
    }
    public sealed class PopulationCarver
    {
        public Guid Character, Body, Session, Tool;
        public PopulationPoint Position;
        public ulong InjuryRevision;
        public bool ConnectedAuthority, Conscious, HoldingSuitableTool, HoldingAction;
        public float ActionRate=1; // Только server-owned hazard impairment, один раз при прогрессе.
    }
    public sealed class PopulationProp
    {
        public Guid Id;
        public PopulationPoint Position;
        public float Radius;
    }

    // Единственная граница сцены: perception/LOS/navigation/sweep/камера/доступные props.
    public interface IPopulationMaterialization { bool IsPublished(Guid agent); }
    // Grant проверяет конкретную пару, не просто чужой reserved prop. Только world owner реализует seam.
    public interface IPopulationPhysicalProps
    {
        bool PropGranted(Guid prop,Guid agent,Guid attack);
        bool PropInUseBy(Guid agent);
    }
    public interface IPopulationWorld
    {
        IReadOnlyList<PopulationTarget> Targets { get; }
        bool ClearLine(Guid ignoreAgent, PopulationPoint from, PopulationPoint to, Guid targetBody);
        bool TryMove(Guid agent,PopulationPoint from,PopulationPoint desired,float radius,float height,bool aerial,out PopulationPoint accepted,bool attackSweep=false);
        bool CanMaterialize(PopulationPoint point,float radius,float height);
        bool NearObserver(PopulationPoint point,float distance);
        bool TryCover(Guid agent,PopulationPoint from,PopulationPoint threat,float radius,float height,out PopulationPoint point);
        bool TryProp(Guid agent,PopulationPoint from,out PopulationProp prop);
        bool PropStillAvailable(Guid prop);
        bool TryCarver(Guid character,out PopulationCarver carver);
    }

    public static class PopulationIds
    {
        public static Guid Derive(Guid scope,string key)
        {
            using(var hash=SHA256.Create()) { var data=Encoding.UTF8.GetBytes(scope.ToString("D")+":"+key);var bytes=hash.ComputeHash(data);var id=new byte[16];Array.Copy(bytes,id,16);return new Guid(id); }
        }
    }
}
