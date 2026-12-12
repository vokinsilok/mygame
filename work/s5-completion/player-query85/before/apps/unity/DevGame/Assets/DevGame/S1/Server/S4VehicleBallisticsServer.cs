using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using DevGame.Prototype.Core;
using DevGame.World.Server;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        sealed class S4VehicleBallisticImpact
        {
            public readonly Guid Shot,Shooter,ShooterBody,Part;
            public readonly string Slot,Identity;
            public readonly S1ItemTemplate Weapon,Ammunition;
            public readonly bool ShooterProtectedAtShot,StartedInsideShape;
            public readonly float Damage,Penetration,Cos,JoulesPerHp,MinimumPenetration;
            public readonly double IncomingJoules,AbsorbedJoules;
            public readonly S4ContactCharacter Rider;
            public S4VehicleBallisticImpact(Round round,Guid part,string slot,S4ContactCharacter rider,float ratio,float cos,
                double incoming,double absorbed,float joulesPerHp,float minimumPenetration,string identity,bool startedInside)
            {Shot=round.Operation;Shooter=round.Shooter;ShooterBody=round.ShooterBody;Part=part;Slot=slot;Rider=rider;
                Weapon=round.Profile.Weapon;Ammunition=round.Profile.Ammunition;ShooterProtectedAtShot=round.ShooterProtectedAtAttack;
                Damage=Mathf.Min(500,round.Profile.Damage*ratio);Penetration=round.Profile.Penetration*ratio;Cos=cos;
                IncomingJoules=incoming;AbsorbedJoules=absorbed;StartedInsideShape=startedInside;JoulesPerHp=joulesPerHp;MinimumPenetration=minimumPenetration;Identity=identity;}
        }
        sealed class S4BallisticCapture
        {
            public Guid Id,Part;
            public S4ContactVehicle Vehicle;
            public S4ContactCharacter Rider;
            public string Slot,Identity;
            public float JoulesPerHp,MinimumPenetration,Cos,Ratio;
            public double IncomingJoules;
            public bool StartedInside;
            public Vector3 Point,Normal;
        }
        // Только живущие rounds/pending events. Durable receipt остаётся главным replay fence после restart.
        readonly Dictionary<Guid,Guid> s4BallisticSeen=new Dictionary<Guid,Guid>();
        int s4BallisticSyncedFrame=-1;
        void SyncS4BallisticQueries()
        {if(s4BallisticSyncedFrame==Time.frameCount)return;Physics.SyncTransforms();s4BallisticSyncedFrame=Time.frameCount;}
        bool S4BallisticSurfaceSpace(Round round)=>s4VehiclesActivated&&round.Space==S4InterestIndex.Surface;
        Session S4BallisticSeatSession(S4LiveVehicle live,S4Vehicle vehicle,int index)
        {
            var seat=vehicle.Seats.FirstOrDefault(s=>s.Index==index&&s.CharacterId!=Guid.Empty);if(seat==null)return null;
            var session=sessions.Values.FirstOrDefault(s=>s.Character==seat.CharacterId&&s.State?.BodyId==seat.BodyId);
            if(session?.Player?.Avatar==null||!Vulnerable(session)||session.State.Vitals.Life==S2LifeState.Dead||
                !session.Player.Avatar.ServerHasVehicleSeat(live.Network.NetworkObjectId,index)||
                S4WorldEnabled&&S4CharacterSpace(session.Character)!=S4InterestIndex.Surface)return null;
            return session;
        }
        IEnumerable<(S4LiveVehicle Live,S4Vehicle Vehicle)> S4BallisticCandidates(Round round,Ray ray,float distance)
        {
            RefreshS4VehicleIndex();
            foreach(var live in s4LiveVehicles.Values)
            {
                if(live.Object==null||live.BallisticRig==null||!live.Network.IsSpawned||!s4VehicleIndex.TryGetValue(live.Id,out var vehicle)||vehicle.Location!=S4VehicleLocation.World)continue;
                if(S4WorldEnabled&&!S4Content.PhysicsSpaces.IsSurfaceObject(live.Object))throw new InvalidOperationException("S4_BALLISTIC_PHYSICS_SPACE");
                var bounds=live.BallisticRig.WorldQueryBounds();
                if(bounds.Contains(ray.origin)||bounds.IntersectRay(ray,out float at)&&at<=distance)yield return (live,vehicle);
            }
        }
        RaycastHit[] S4ProjectileQuery(Round round,Vector3 origin,Vector3 direction,float distance)
        {
            var scene=S4PhysicsScene(round.Space);
            if(!S4BallisticSurfaceSpace(round))return S4PhysicsQuery.RaycastAll(scene,origin,direction,distance,Physics.DefaultRaycastLayers);
            SyncS4BallisticQueries();var result=new List<RaycastHit>();var ray=new Ray(origin,direction);
            foreach(var hit in S4PhysicsQuery.RaycastAll(scene,origin,direction,distance,Physics.DefaultRaycastLayers))
            {
                var motor=hit.collider.GetComponentInParent<S4VehicleServerMotor>();
                // Только подтверждённый current vehicle заменяется своей точной query геометрией.
                if(motor!=null&&s4LiveVehicles.TryGetValue(motor.VehicleId,out var own)&&own.Motor==motor&&own.BallisticRig!=null)continue;
                result.Add(hit);
            }
            foreach(var pair in S4BallisticCandidates(round,ray,distance))
            {
                var live=pair.Live;var vehicle=pair.Vehicle;
                foreach(var part in live.BallisticRig.Parts)
                {
                    if(!s3Realm.Vehicles.Parts.Any(p=>p.HolderId==vehicle.Id&&p.SlotId==part.SlotId&&p.Location==S4VehiclePartLocation.Installed))continue;
                    foreach(var shape in part.QueryShapes)AddShape(shape,live,ray,distance,result);
                }
                foreach(var seat in live.BallisticRig.Seats)
                    if(S4BallisticSeatSession(live,vehicle,seat.SeatIndex)!=null)
                        foreach(var body in seat.BodyShapes)AddShape(body.Shape,live,ray,distance,result);
            }
            if(result.Count>=512)throw new InvalidOperationException("S4_BALLISTIC_QUERY_BUDGET");return result.ToArray();
        }
        static void AddShape(Collider shape,S4LiveVehicle live,Ray ray,float distance,List<RaycastHit> result)
        {
            if(shape==null||!shape.enabled||!shape.isTrigger||shape.gameObject.layer!=S4VehicleBallisticRig.QueryLayer||
                shape.gameObject.scene.handle!=live.Object.scene.handle||!shape.transform.IsChildOf(live.Object.transform))
                throw new InvalidOperationException("S4_BALLISTIC_QUERY_BINDING_CHANGED");
            if(shape.Raycast(ray,out var hit,distance))
            {if(!float.IsFinite(hit.distance)||hit.distance<0||hit.distance>distance)throw new InvalidOperationException("S4_BALLISTIC_HIT_DISTANCE");result.Add(hit);return;}
            // После выхода из панели старт следующего сегмента может уже лежать внутри engine/wheel volume.
            // Identity берётся из настоящего collider raycast, containment — из его точной convex primitive.
            if((shape.ClosestPoint(ray.origin)-ray.origin).sqrMagnitude<=1e-10f)
            {
                float reach=Mathf.Max(distance,shape.bounds.size.magnitude+1);
                if(!shape.Raycast(new Ray(ray.origin+ray.direction*reach,-ray.direction),out hit,reach+.01f))throw new InvalidOperationException("S4_BALLISTIC_INSIDE_EXIT");
                hit.point=ray.origin;hit.normal=-hit.normal;hit.distance=0;result.Add(hit);
            }
        }
        bool RaycastS4Projectile(Round round,Vector3 direction,float distance,out RaycastHit hit)
        {
            if(!S4BallisticSurfaceSpace(round))return S4PhysicsScene(round.Space).Raycast(round.Position,direction,out hit,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            var hits=S4ProjectileQuery(round,round.Position,direction,distance);hit=hits.OrderBy(h=>h.distance).FirstOrDefault();return hit.collider!=null;
        }
        bool S4ProjectileObstacle(Round round,Vector3 origin,Vector3 direction,float distance,Collider current)
            =>distance>.00001f&&S4ProjectileQuery(round,origin,direction,distance).Any(h=>h.collider!=current);
        bool TryS4BallisticBinding(Collider collider,out S4LiveVehicle live,out S4VehicleBallisticPartBinding part,out S4VehicleBallisticSeatBinding seat,out S4VehicleBallisticBodyShape body)
        {
            live=null;part=null;seat=null;body=null;
            var rig=collider==null?null:collider.GetComponentInParent<S4VehicleBallisticRig>();if(rig==null)return false;
            var motor=rig.GetComponent<S4VehicleServerMotor>();
            if(motor==null||!s4LiveVehicles.TryGetValue(motor.VehicleId,out live)||live.Motor!=motor||live.BallisticRig!=rig||live.Object!=rig.gameObject||
                collider.gameObject.scene.handle!=live.Object.scene.handle||!collider.isTrigger||collider.gameObject.layer!=S4VehicleBallisticRig.QueryLayer)
                throw new InvalidOperationException("S4_BALLISTIC_TARGET_EPOCH");
            part=rig.Parts.SingleOrDefault(p=>p.QueryShapes.Contains(collider));
            foreach(var candidate in rig.Seats)
            {
                var shape=candidate.BodyShapes.SingleOrDefault(s=>s.Shape==collider);if(shape==null)continue;
                if(seat!=null||part!=null)throw new InvalidOperationException("S4_BALLISTIC_AMBIGUOUS_SHAPE");seat=candidate;body=shape;
            }
            if(part==null&&body==null)throw new InvalidOperationException("S4_BALLISTIC_UNBOUND_SHAPE");return true;
        }
        static double S4BulletJoules(Round round)=>.5d*(round.Profile.ProjectileGrams/1000d)*round.Velocity.sqrMagnitude;
        S4BallisticCapture CaptureS4BallisticImpact(Round round,RaycastHit hit,Vector3 direction,float ratio,bool rider)
        {
            if(!TryS4BallisticBinding(hit.collider,out var live,out var part,out var seat,out var body)||rider!=(body!=null))return null;
            if(round.Space!=S4InterestIndex.Surface||round.Operation==Guid.Empty||round.Shooter==Guid.Empty||round.ShooterBody==Guid.Empty||
                round.Profile==null||!float.IsFinite(ratio)||ratio<=0||ratio>4||!double.IsFinite(S4BulletJoules(round))||S4BulletJoules(round)<=0)
                throw new InvalidOperationException("S4_BALLISTIC_SOURCE");
            var vehicle=CaptureS4ContactVehicle(live);Guid partId=Guid.Empty;S4ContactCharacter target=null;
            if(rider)
            {
                var session=S4BallisticSeatSession(live,s4VehicleIndex[live.Id],seat.SeatIndex);if(session==null)return null;
                var actual=vehicle.Occupants.SingleOrDefault(c=>c.Character==session.Character&&c.Body==session.State.BodyId&&c.SeatIndex==seat.SeatIndex);
                if(actual==null)return null;
                if((actual.Position.Vector()-seat.SeatAnchor.position).sqrMagnitude>.000004f||
                    (session.Player.Avatar.VehicleSeatEyePosition-seat.EyeAnchor.position).sqrMagnitude>.000004f)throw new InvalidOperationException("S4_BALLISTIC_SEAT_ANCHOR_BINDING");
                target=CaptureS4ContactCharacter(session,actual.Position.Vector(),body.Part,live.Id,seat.SeatIndex);if(target==null)return null;
            }
            else
            {
                var installed=s3Realm.Vehicles.Parts.SingleOrDefault(p=>p.HolderId==live.Id&&p.SlotId==part.SlotId&&p.Location==S4VehiclePartLocation.Installed);
                if(installed==null)return null;partId=installed.Id;
            }
            string identity=S3Hash("S4_BULLET_TARGET_1:"+round.Operation+":"+round.Shooter+":"+round.ShooterBody+":"+((int)round.Profile.Weapon).ToString(CultureInfo.InvariantCulture)+":"+((int)round.Profile.Ammunition).ToString(CultureInfo.InvariantCulture)+":"+
                (rider?"body:"+target.Body:"part:"+partId));
            Guid id=S1InventoryCatalog.DeterministicId(worldId,"s4-bullet-target:"+identity);
            var active=new HashSet<Guid>(rounds.Select(r=>r.Operation));foreach(var pending in s4PendingVehicleContacts.Values.Where(c=>c.Ballistic!=null))active.Add(pending.Ballistic.Shot);
            foreach(var expired in s4BallisticSeen.Where(p=>!active.Contains(p.Value)).Select(p=>p.Key).ToArray())s4BallisticSeen.Remove(expired);
            if(s4BallisticSeen.ContainsKey(id)||s4PendingVehicleContacts.ContainsKey(id))return null;
            // Проверяется до изменения Round material continuation; backpressure сохраняет тот же выстрел.
            if(s4BallisticSeen.Count>=8192||s4PendingVehicleContacts.Count>=1024||s4PendingVehicleContacts.Values.Count(c=>c.Vehicles().Any(v=>v.Vehicle==live.Id))>=64)
                throw new InvalidOperationException("S2_COMBAT_QUEUE_FULL");
            return new S4BallisticCapture{Id=id,Part=partId,Vehicle=vehicle,Rider=target,Slot=part?.SlotId??"",Identity=identity,
                JoulesPerHp=part?.JoulesPerHp??0,MinimumPenetration=part?.MinimumPenetration??0,Ratio=ratio,
                StartedInside=hit.distance==0&&(hit.collider.ClosestPoint(round.Position)-round.Position).sqrMagnitude<=1e-10f,Cos=Mathf.Clamp01(Mathf.Abs(Vector3.Dot(-direction.normalized,hit.normal))),IncomingJoules=S4BulletJoules(round),Point=hit.point,Normal=hit.normal};
        }
        void RecordS4BallisticImpact(Round round,S4BallisticCapture captured,double remainingJoules)
        {
            if(captured==null)return;
            double absorbed=Math.Max(0,Math.Min(captured.IncomingJoules,captured.IncomingJoules-remainingJoules));
            var impact=new S4VehicleBallisticImpact(round,captured.Part,captured.Slot,captured.Rider,captured.Ratio,captured.Cos,captured.IncomingJoules,absorbed,captured.JoulesPerHp,captured.MinimumPenetration,captured.Identity,captured.StartedInside);
            var contact=new S4CollisionContact(captured.Id,worldId,s4WorldBoot,s4VehicleEpoch,s4WorldCoordinator,S4VehicleNow,round.Space,captured.Vehicle,impact,captured.Point,captured.Normal,checked(++s4VehicleImpactSequence));
            if(contact.Coordinator==Guid.Empty)throw new InvalidOperationException("S4_BALLISTIC_COORDINATOR_REQUIRED");
            s4BallisticSeen[captured.Id]=round.Operation;s4PendingVehicleContacts.Add(contact.Id,contact);
            var live=s4LiveVehicles[captured.Vehicle.Vehicle];live.Collisions.Add(contact);live.Frozen=true;
        }
        bool HandleS4VehicleRiderImpact(Round round,RaycastHit hit,Vector3 direction,float energy)
        {
            if(!TryS4BallisticBinding(hit.collider,out _,out _,out var seat,out _)||seat==null)return false;
            var captured=CaptureS4BallisticImpact(round,hit,direction,energy,true);RecordS4BallisticImpact(round,captured,0);return true;
        }
        void StageS4VehicleBallisticDamage(S3Work work,S4CollisionContact contact,string fingerprint)
        {
            var hit=contact.Ballistic;var target=contact.First;var fleet=work.Realm.Vehicles;
            if(hit.Rider!=null){StageS4RiderBulletDamage(work,contact,hit);return;}
            var vehicle=fleet.Vehicles.Single(v=>v.Id==target.Vehicle);
            if(vehicle.OwnerId!=target.Owner||vehicle.OwnerKind!=target.OwnerKind||!fleet.Parts.Any(p=>p.Id==hit.Part&&p.HolderId==target.Vehicle&&p.SlotId==hit.Slot&&p.Location==S4VehiclePartLocation.Installed))
                throw new InvalidOperationException("S4_COLLISION_PROPERTY_GENERATION_FENCE");
            bool self=vehicle.OwnerKind==S4VehicleOwnerKind.Character&&vehicle.OwnerId==hit.Shooter;
            if(vehicle.OwnerKind!=S4VehicleOwnerKind.Common&&!self&&(hit.ShooterProtectedAtShot||target.ProtectedAtImpact))return;
            vehicle.LastCombatUnixSeconds=Math.Max(vehicle.LastCombatUnixSeconds,contact.UnixSeconds);
            if(work.Characters.TryGetValue(hit.Shooter,out var source)&&source.BodyId==hit.ShooterBody&&source.Vitals.Life!=S2LifeState.Dead)
            {MarkS3Combat(source,contact.UnixSeconds);work.RequiredCharacterWrites.Add(source.CharacterId);}
            if(hit.AbsorbedJoules<=0||hit.Penetration*hit.Cos<hit.MinimumPenetration)return;
            var seats=vehicle.Seats.Where(s=>s.CharacterId!=Guid.Empty).Select(s=>new S4VehicleSeat{Index=s.Index,CharacterId=s.CharacterId,BodyId=s.BodyId}).ToArray();
            float amount=(float)Math.Min(100,hit.AbsorbedJoules/hit.JoulesPerHp);
            var displaced=S4VehicleRules.ApplyBallisticDamage(fleet,S1InventoryCatalog.DeterministicId(work.Operation,"ballistic-part"),vehicle.Id,hit.Part,amount,fingerprint,contact.UnixSeconds,S4VehicleSettingsFor(work.Realm));
            foreach(var seat in seats.Where(s=>displaced.Contains(s.CharacterId)))
                if(work.Characters[seat.CharacterId].BodyId==seat.BodyId&&work.Characters[seat.CharacterId].Vitals.Life!=S2LifeState.Dead)StageS4VehicleRelease(work,seat.CharacterId,seat.BodyId,vehicle.Id,true);
        }
        void StageS4RiderBulletDamage(S3Work work,S4CollisionContact contact,S4VehicleBallisticImpact hit)
        {
            var target=hit.Rider;
            if(hit.Shooter!=target.Character&&(hit.ShooterProtectedAtShot||target.ProtectedAtImpact)||!S4ContactBodyCurrent(work,target))return;
            var before=work.Characters[target.Character];var next=S2Rules.ProposeBallisticHit(before,target.Part,hit.Damage,hit.Penetration,hit.Cos,out _);
            bool injured=HasExternalInjury(before,next),interrupted=injured||before.Craft!=null&&next.Craft==null;var plan=S4Plan(work);
            // Armor wear тоже durable, даже когда броня поглотила весь HP damage.
            work.Characters[target.Character]=next;work.RequiredCharacterWrites.Add(target.Character);
            var vehicle=work.Realm.Vehicles.Vehicles.Single(v=>v.Id==contact.First.Vehicle);
            vehicle.LastCombatUnixSeconds=Math.Max(vehicle.LastCombatUnixSeconds,contact.UnixSeconds);
            if(injured)MarkS3Combat(next,contact.UnixSeconds);
            if(work.Characters.TryGetValue(hit.Shooter,out var source)&&source.BodyId==hit.ShooterBody&&source.Vitals.Life!=S2LifeState.Dead)
            {MarkS3Combat(source,contact.UnixSeconds);work.RequiredCharacterWrites.Add(source.CharacterId);}
            if(!interrupted)return;
            plan.Injuries[target.Character]=target;
            var session=work.Sessions.FirstOrDefault(s=>s.Character==target.Character);
            if(session?.SurvivalJob!=null&&session.SurvivalJob.BunkerId!=Guid.Empty)EditS3JobReservation(work.Realm,session.SurvivalJob,false);
            if(next.Vitals.Life!=S2LifeState.Dead)return;
            S4VehiclePose safe=null;
            bool attached=session?.Player?.Avatar!=null&&s4LiveVehicles.TryGetValue(target.SeatVehicle,out var carrier)&&session.Player.Avatar.ServerHasVehicleSeat(carrier.Network.NetworkObjectId,target.SeatIndex)&&
                session.Player.Avatar.ServerVehicleSeatBindingId==target.SeatBinding;
            if(attached){safe=ReserveS4VehicleExit(work,target.Character,target.SeatVehicle,true)??throw new InvalidOperationException("S4_COLLISION_NO_SAFE_BODY");next.X=safe.X;next.Y=safe.Y;next.Z=safe.Z;}
            Guid deathOperation=S1InventoryCatalog.DeterministicId(work.Operation,"rider-death:"+target.Body);
            var death=S2LifeRules.ProposeDeath(next,deathOperation,S1InventoryCatalog.DeterministicId(deathOperation,"corpse"),DateTimeOffset.FromUnixTimeSeconds(work.Now));
            work.Characters[target.Character]=death.Character;
            work.AdditionalEntities.Add(new EntityWrite(death.Corpse.Id,"corpse",0,S2Corpse.Format,death.Corpse.Encode(),false,DateTimeOffset.FromUnixTimeSeconds(death.Corpse.ExpiresUnixSeconds)));
            S4VehicleRules.DropCarriedParts(work.Realm.Vehicles,target.Character,target.Body,death.Corpse.Id);S4VehicleRules.ReleaseOccupant(work.Realm.Vehicles,target.Character,target.Body);
            if(safe!=null)plan.Exits.Add(new S4VehicleExit{Character=target.Character,Body=target.Body,Vehicle=target.SeatVehicle,Position=new Vector3(safe.X,safe.Y,safe.Z),Yaw=safe.Yaw});
        }
        void PublishS4BallisticVehicleUi(S4CollisionContact contact)
        {
            if(contact.Ballistic==null||!s4LiveVehicles.TryGetValue(contact.First.Vehicle,out var live))return;
            foreach(var session in sessions.Values.Where(s=>s.Player!=null&&(s.Player.transform.position-live.Body.position).sqrMagnitude<144))
                try{SendS3(session,new JObject{["type"]="vehicle-inspection",["operation"]=Guid.Empty.ToString("D"),["detail"]=ProjectS4VehicleInspection(session,live.Id)});}
                catch(InvalidOperationException){} // Прежние access/range/admission проверки сохраняют приватность UI.
        }
    }
}
