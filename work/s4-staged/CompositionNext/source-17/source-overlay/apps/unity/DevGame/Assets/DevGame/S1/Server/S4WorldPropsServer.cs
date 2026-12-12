using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DevGame.S1.Zone.Server;
using DevGame.World.Population;
using DevGame.World.Server;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        S4WorldPropContent s4PropContent;
        IReadOnlyList<S4WorldPropBinding> s4PropDefinitions;
        string s4PropSignature;
        S4WorldPropState s4WorldProps;
        long s4WorldPropsVersion;
        readonly Dictionary<Guid,S4WorldPropReplica> s4PropReplicas=new Dictionary<Guid,S4WorldPropReplica>();
        readonly HashSet<Guid> s4PropPreloads=new HashSet<Guid>();
        readonly Dictionary<Guid,S4WorldPropSignal> s4PropSignals=new Dictionary<Guid,S4WorldPropSignal>();
        bool s4PopulationDeferred;
        Session s4PopulationBootstrapSession;
        void PrepareS4WorldPropContent()
        {
            if(s4PropContent!=null)return;
            s4PropContent=game.GetComponent<S4WorldPropContent>()??throw new InvalidDataException("S4_WORLD_PROP_AUTHORED_CONTENT_REQUIRED");
            s4PropDefinitions=s4PropContent.Read(game.Network);s4PropSignature=s4PropContent.Signature();
        }
        async Task ReloadS4WorldProps()
        {
            if(s4PropContent==null)return;
            var row=await store.ReadEntityAsync(worldId,S4WorldPropSnapshot.Root(worldId),lifetime.Token);
            if(row!=null&&s4Population==null)throw new InvalidDataException("S4_WORLD_PROP_ORPHAN_POPULATION");
            s4WorldPropsVersion=row?.Version??0;s4WorldProps=S4WorldPropSnapshot.Read(worldId,s4PropSignature,row,s4PropDefinitions,s4PopulationProfiles,s4Population);
        }
        async Task RestoreS4WorldProps()
        {
            await ReloadS4WorldProps();if(s4WorldProps!=null)return;
            if(!s4PropContent.ConfirmedSeed(worldId,out var authorised))throw new InvalidDataException("S4_WORLD_PROP_EXPLICIT_CONTENT_OPERATION_REQUIRED");
            var operation=PopulationIds.Derive(worldId,"world-prop-seed:1");
            if(await store.LoadWorldOperationAsync(worldId,operation,lifetime.Token)!=null)throw new InvalidDataException("S4_WORLD_PROP_SEED_RECEIPT_WITHOUT_ROOT");
            var next=S4WorldPropSnapshot.Create(worldId,s4PropSignature,s4PropDefinitions);
            if(!await CommitS4PopulationCheckpoint(s4Population.Copy(),operation,Encoding.UTF8.GetBytes("S4_WORLD_PROP_CONTENT_1:"+authorised.ToString("D")+":"+s4PropSignature),next))throw new InvalidDataException("S4_WORLD_PROP_CONTENT_COORDINATOR_BUSY");
        }
        // После настоящего PrepareCharacter и первого WorldBootstrap, под тем же world gate.
        async Task EnsureS4PopulationForAdmission(Session session)
        {
            if(!S4WorldEnabled||!s4PopulationDeferred)return;
            await s4WorldGate.WaitAsync(lifetime.Token);
            try
            {
                if(!s4PopulationDeferred)return;
                if(session?.State==null||session.Version<=0||session.Character!=s4WorldCoordinator||session.Closing||stopping||session.Authority==null||!session.Authority.IsActive(Time.realtimeSinceStartupAsDouble))throw new InvalidOperationException("S4_POPULATION_FIRST_CHARACTER_REQUIRED");
                s4PopulationBootstrapSession=session;
                await RestoreS4PopulationHost();
                if(s4Population==null||s4WorldProps==null)throw new InvalidOperationException("S4_POPULATION_FIRST_CONTENT_UNCONFIRMED");
                s4PopulationDeferred=false;ActivateS4PopulationHost();
            }
            finally{s4PopulationBootstrapSession=null;s4WorldGate.Release();}
        }
        bool S4PopulationSurfaceSession(Session session)=>S4SimulatedBody(session)&&S4CharacterSpace(session.Character)==S4InterestIndex.Surface&&S4Content.PhysicsSpaces.IsSurfaceObject(session.Player.gameObject);
        bool S4WorldPropGrant(Guid prop,Guid owner,Guid attack)=>s4WorldProps!=null&&s4WorldProps.Props.Any(p=>p.Id==prop&&p.Stage==S4WorldPropStage.Held&&p.OwnerAgent==owner&&p.Attack==attack);
        bool S4WorldPropInUse(Guid owner)=>s4WorldProps!=null&&s4WorldProps.Props.Any(p=>p.OwnerAgent==owner&&p.Stage!=S4WorldPropStage.Idle);
        IEnumerable<PopulationSceneProp> S4WorldPropScene()=>s4WorldProps==null?Enumerable.Empty<PopulationSceneProp>():s4WorldProps.Props.Where(p=>s4PropReplicas.ContainsKey(p.Id)).Select(p=>new PopulationSceneProp{Id=p.Id,Body=s4PropReplicas[p.Id].Body,Radius=p.Radius,WorldOwned=true,Available=p.Stage==S4WorldPropStage.Idle&&!s4PropReplicas[p.Id].AwaitingCommit&&!S4PopulationProtected(p.Position)});
        S4WorldPropState PrepareS4WorldPropTransition(PopulationState population,S4WorldPropState basis=null)
        {
            if(s4WorldProps==null&&basis==null)return null;
            var next=(basis??s4WorldProps).Copy();if(basis==null)next.Revision=checked(next.Revision+1);
            foreach(var p in next.Props)
            {
                if(basis==null&&p.Stage!=S4WorldPropStage.Idle&&s4PropReplicas.TryGetValue(p.Id,out var runtime))
                {p.Position=runtime.Body.position;p.Rotation=runtime.Body.rotation;p.Velocity=runtime.CurrentVelocity;p.AngularVelocity=runtime.CurrentAngularVelocity;}
                // Резервация принадлежит конкретной паре agent/attack. Чужая отмена её не меняет.
                if(p.Stage!=S4WorldPropStage.Held)continue;
                var a=population.Agents.SingleOrDefault(a=>a.Id==p.OwnerAgent);var attack=a?.Attack;
                if(a==null||a.Health<=0||attack==null||attack.Id!=p.Attack||attack.Prop!=p.Id||attack.Stage==PopulationAttackStage.Recovery)
                {p.Stage=S4WorldPropStage.Settling;p.Velocity=p.AngularVelocity=Vector3.zero;continue;}
                if(attack.Stage==PopulationAttackStage.Commit)
                {
                    var profile=s4PopulationProfiles[p.Profile].Attacks[p.Slot];var aim=V(attack.Aim)+Vector3.up*.65f;
                    if(S4PopulationProtected(p.Position)||S4PopulationProtected(V(a.Position))||!s4PopulationWorld.ClearLine(a.Id,S4PopulationContent.Point(p.Position),S4PopulationContent.Point(aim),attack.Target))
                    {p.Stage=S4WorldPropStage.Settling;p.Velocity=p.AngularVelocity=Vector3.zero;continue;}
                    p.Stage=S4WorldPropStage.Flight;p.Velocity=(aim-p.Position).normalized*profile.Speed;p.AngularVelocity=Vector3.zero;
                }
            }
            foreach(var a in population.Agents.Where(a=>a.Attack!=null&&a.Attack.Prop!=Guid.Empty&&a.Attack.Stage==PopulationAttackStage.Windup))
            {
                var attack=a.Attack;var p=next.Props.SingleOrDefault(p=>p.Id==attack.Prop)??throw new InvalidDataException("S4_WORLD_PROP_ATTACK_UNKNOWN");
                if(p.Stage==S4WorldPropStage.Held&&p.OwnerAgent==a.Id&&p.Attack==attack.Id)continue;
                // Это не может быть другой flight/claim или stale proposal. Stop, без release чужого UID.
                if(p.Stage!=S4WorldPropStage.Idle||!s4PropReplicas.TryGetValue(p.Id,out var runtime)||runtime.AwaitingCommit||S4PopulationProtected(p.Position)||S4PopulationProtected(V(a.Position)))throw new InvalidOperationException("S4_WORLD_PROP_RESERVATION_CONFLICT");
                if(!s4PopulationWorld.TryMove(p.Id,S4PopulationContent.Point(p.Position),attack.PropOrigin,p.Radius,p.Radius*2,true,out var accepted)||PopulationPoint.Distance(accepted,attack.PropOrigin)>.01f)throw new InvalidOperationException("S4_WORLD_PROP_GRAB_OBSTRUCTED");
                p.Stage=S4WorldPropStage.Held;p.Generation=checked(p.Generation+1);p.OwnerAgent=a.Id;p.Attack=attack.Id;p.AttackSequence=attack.Sequence;p.Profile=a.Profile;p.Slot=attack.Slot;p.Position=V(attack.PropOrigin);p.Velocity=p.AngularVelocity=Vector3.zero;p.HitBodies.Clear();
            }
            S4WorldPropSnapshot.Validate(next,worldId,s4PropSignature,s4PropDefinitions,s4PopulationProfiles,population);return next;
        }
        bool S4WorldPropGeometry(Guid uid,Vector3 position,Vector3 velocity)
        {
            // Pin охватывает следующий physics step и предзагрузку; за неподготовленную грань body не идёт.
            var future=position+velocity*Math.Max(.1f,Time.fixedDeltaTime*2);var center=(position+future)*.5f;
            return PrepareS4ActorPhysics(uid,S4InterestIndex.Surface,center,Vector3.Distance(position,future)*.5f+3);
        }
        Guid S4WorldPropBody(Collider collider)
        {
            if(collider==null||!S4Content.PhysicsSpaces.IsSurfaceObject(collider.gameObject))return Guid.Empty;
            foreach(var session in sessions.Values.Where(S4PopulationSurfaceSession))if(collider.transform==session.Player.transform||collider.transform.IsChildOf(session.Player.transform)){s4PopulationBodyOwners[session.State.BodyId]=session.Character;return session.State.BodyId;}
            foreach(var pair in s4PopulationReplicas)if(pair.Value!=null&&(collider.transform==pair.Value.transform||collider.transform.IsChildOf(pair.Value.transform)))return pair.Key;
            return Guid.Empty;
        }
        bool QueueS4WorldPropContact(S4WorldPropSignal signal)
        {
            if(!s4PopulationActive||s4PopulationFailed||stopping||signal.Boot!=s4WorldBoot||s4WorldProps==null||!s4PropReplicas.TryGetValue(signal.Prop,out var runtime)||!runtime.IsSpawned||!S4Content.PhysicsSpaces.IsSurfaceObject(runtime.gameObject))return false;
            var p=s4WorldProps.Props.Single(x=>x.Id==signal.Prop);
            if(p.Generation!=signal.Generation||p.Stage!=S4WorldPropStage.Flight&&p.Stage!=S4WorldPropStage.Settling||s4PropSignals.ContainsKey(p.Id))return false;
            Guid body=S4WorldPropBody(signal.Collider);
            signal.VictimBody=body;
            var npc=s4Population.Agents.SingleOrDefault(a=>a.Id==body);
            signal.DamageableAtContact=!S4PopulationProtected(signal.Contact)&&(npc!=null?npc.Materialized&&npc.Health>0&&!S4PopulationProtected(V(npc.Position)):s4PopulationWorld.Targets.Any(t=>t.Body==body&&t.Alive&&t.Attackable));
            if(!signal.Rest&&p.Stage==S4WorldPropStage.Settling&&(body==Guid.Empty||body==p.OwnerAgent||p.HitBodies.Contains(body)))return false;
            if(signal.Rest&&p.Stage!=S4WorldPropStage.Settling)return false;
            if(s4PropSignals.Count>=S4WorldPropSnapshot.Maximum)throw new InvalidOperationException("S4_WORLD_PROP_CONTACT_BACKPRESSURE");
            s4PropSignals.Add(p.Id,signal);return true;
        }
        async Task<bool> DrainS4WorldPropContacts()
        {
            foreach(var pair in s4PropSignals.ToArray())
            {
                var signal=pair.Value;var next=s4WorldProps.Copy();var p=next.Props.Single(x=>x.Id==pair.Key);
                if(signal.Boot!=s4WorldBoot||signal.Generation!=p.Generation||p.Stage==S4WorldPropStage.Idle){s4PropSignals.Remove(pair.Key);continue;}
                var population=s4Population.Copy();population.Revision=checked(population.Revision+1);next.Revision=checked(next.Revision+1);
                p.Position=signal.Position;p.Rotation=signal.Rotation;p.Velocity=signal.Velocity;p.AngularVelocity=signal.AngularVelocity;
                Guid body=signal.VictimBody;
                if(!signal.Rest&&body!=Guid.Empty&&body!=p.OwnerAgent&&!p.HitBodies.Contains(body))
                {
                    if(p.HitBodies.Count>=64)throw new InvalidOperationException("S4_WORLD_PROP_ATTACK_CONTACT_LIMIT");
                    p.HitBodies.Add(body);var npc=population.Agents.SingleOrDefault(a=>a.Id==body);
                    var profile=s4PopulationProfiles[p.Profile];bool hostile=npc==null||s4PopulationProfiles[npc.Profile].Faction!=profile.Faction;
                    bool damageable=signal.DamageableAtContact&&(npc==null||npc.Health>0);
                    if(hostile&&damageable)
                    {
                        if(npc!=null)population=s4PopulationSimulation.ProposeAgentDamage(population,npc.Id,profile.Attacks[p.Slot].Damage);
                        else
                        {if(population.PendingImpacts.Count>=PopulationSimulation.MaxPendingImpacts)throw new InvalidOperationException("S4_WORLD_PROP_IMPACT_BACKPRESSURE");
                            population.PendingImpacts.Add(new PopulationImpact{Operation=PopulationIds.Derive(p.Attack,"victim:"+body.ToString("D")),Attack=p.Attack,Attacker=p.OwnerAgent,VictimBody=body,Profile=p.Profile,Slot=p.Slot,AttackSequence=p.AttackSequence,Origin=S4PopulationContent.Point(signal.Position),Contact=S4PopulationContent.Point(signal.Contact)});}
                    }
                }
                if(signal.Rest)p.Return();else p.Stage=S4WorldPropStage.Settling;
                // Contact/HP или outbox/prop stage сохраняются вместе. Будущий damage commit — отдельная стадия.
                var op=PopulationIds.Derive(p.Id,"physics:"+signal.Generation+":"+next.Revision);
                if(!await CommitS4PopulationCheckpoint(population,op,Encoding.UTF8.GetBytes("S4_WORLD_PROP_PHYSICS_1:"+next.Revision),next))return false;
                s4PropSignals.Remove(pair.Key);ProjectS4WorldProps();
            }
            return true;
        }
        void ProjectS4WorldProps()
        {
            if(s4WorldProps==null||!s4PopulationActive)return;
            foreach(var p in s4WorldProps.Props)
            {
                bool needed=p.Stage!=S4WorldPropStage.Idle||s4PopulationWorld.NearObserver(S4PopulationContent.Point(p.Position),PopulationSimulation.DematerializeDistance);
                if(!needed)
                {
                    if(s4PropReplicas.TryGetValue(p.Id,out var old))
                    {old.StopPhysics();if(!s4PopulationPublication(p.Id,old.gameObject,false))throw new InvalidOperationException("S4_WORLD_PROP_DESPAWN_UNCONFIRMED");s4PropReplicas.Remove(p.Id);Destroy(old.gameObject);}
                    if(s4PropPreloads.Remove(p.Id)&&!s4PopulationPublication(p.Id,null,false))throw new InvalidOperationException("S4_WORLD_PROP_PRELOAD_RELEASE_UNCONFIRMED");continue;
                }
                if(!s4PropReplicas.TryGetValue(p.Id,out var live))
                {
                    if(!S4WorldPropGeometry(p.Id,p.Position,p.Velocity)){s4PropPreloads.Add(p.Id);continue;}
                    var def=s4PropDefinitions.Single(d=>Guid.Parse(d.AuthoredId)==p.Authored);var root=Instantiate(def.Prefab,p.Position,p.Rotation);
                    // Одна физическая поверхность; XYZ не меняется при переносе в PhysicsScene.
                    S4Content.PhysicsSpaces.MoveTransient(root,S4InterestIndex.Surface);live=root.GetComponent<S4WorldPropReplica>();
                    live.PrepareServer(p.Id,s4WorldBoot,p.Generation,p.Stage,p.Position,p.Rotation,QueueS4WorldPropContact,(point,velocity)=>S4WorldPropGeometry(p.Id,point,velocity));
                    s4PropReplicas.Add(p.Id,live);bool published=false;
                    try{published=s4PopulationPublication(p.Id,root,true);}finally{if(!published){s4PropReplicas.Remove(p.Id);Destroy(root);}}
                    if(!published){s4PropPreloads.Add(p.Id);continue;}s4PropPreloads.Remove(p.Id);
                }
                if(s4PropSignals.ContainsKey(p.Id))continue; // Ещё не ACK: не возобновлять физику из projection.
                if(p.Stage!=S4WorldPropStage.Idle&&!S4WorldPropGeometry(p.Id,p.Position,p.Velocity))continue;
                live.Accept(p.Generation,p.Stage,p.Position,p.Rotation,p.Velocity,p.AngularVelocity);
                if(p.Stage==S4WorldPropStage.Idle)ReleaseS4ActorPhysics(p.Id);
            }
        }
        void StopS4WorldPropPhysics(Guid uid){if(s4PropReplicas.TryGetValue(uid,out var value))value.StopPhysics();}
        void FreezeS4WorldPropsForShutdown(){foreach(var prop in s4PropReplicas.Values)prop.FreezeForCommit();}
        void ReleaseS4WorldPropsForShutdown()
        {
            foreach(var pair in s4PropReplicas.ToArray()){pair.Value.StopPhysics();if(!s4PopulationPublication(pair.Key,pair.Value.gameObject,false))throw new InvalidOperationException("S4_WORLD_PROP_STOP_DESPAWN_PENDING");Destroy(pair.Value.gameObject);s4PropReplicas.Remove(pair.Key);}
            foreach(var uid in s4PropPreloads.ToArray()){if(!s4PopulationPublication(uid,null,false))throw new InvalidOperationException("S4_WORLD_PROP_STOP_PRELOAD_PENDING");s4PropPreloads.Remove(uid);}
        }
    }
}
