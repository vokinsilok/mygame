using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        sealed class S4VehicleWorkContinuity
        {
            public Guid Id,Actor,Body,Session,Vehicle,Tool;
            public ulong Peer,DamageRevision;
            public Vector3 ActorPosition,VehiclePosition;
            public long Since,LastSample,LockRevision;
            public double Roll;
            public bool Interrupted,NeedsTechnician;
            public S4VehicleLocation Location;
        }
        readonly Dictionary<Guid,double> s4VehicleOperationRolls=new Dictionary<Guid,double>();
        void PrepareS4VehicleRequest(JObject request)
        {
            if((string)request["action"]!="vehicle")return;
            if(!Guid.TryParse((string)S3Args(request)["vehicle"],out var id)||!s4LiveVehicles.TryGetValue(id,out var live))return;
            if(!live.Frozen&&live.Motor.TryCaptureTrustedSample(out var sample))((IS4VehiclePhysicsAuthority)this).PublishPhysics(sample);
        }
        bool ApplyS4VehicleIntent(S3Work work,string action,JObject args)
        {
            if(action!="vehicle")return false;
            if(s4VehicleBooting||s4VehicleSettings==null||work.Realm.Vehicles.RuntimeEpoch!=s4VehicleEpoch)throw new InvalidOperationException("S4_VEHICLE_RUNTIME_NOT_READY");
            var command=ParseS4VehicleCommand(args);
            if(S4VehicleRequiresQuote(command)&&work.VehicleConfirmation==null)throw new InvalidOperationException("Сначала получите смету и отдельно подтвердите действие");
            var context=BuildS4VehicleContext(work,command,true,out var liveSession,out var identity);
            var actor=work.Characters[work.Actor];var vehicle=work.Realm.Vehicles.Vehicles.Single(v=>v.Id==command.VehicleId);
            long simulation=context.SimulationMilliseconds;var p=liveSession.Player.transform.position;
            if(work.VehicleConfirmation!=null)ValidateS4VehicleConfirmation(work,command,context,liveSession);
            var result=S4VehicleRules.ApplyIntent(work.Realm.Vehicles,work.Realm.Society,work.Characters,work.Operation,command,context,S4VehicleRequestSettings(work),SocietySettings(work.Realm,work.Characters));
            if(command.Action==S4VehicleAction.Exit)
            {
                var exit=context.ExitPose;work.S4Vehicles.Exits.Add(new S4VehicleExit{Character=work.Actor,Body=actor.BodyId,Vehicle=vehicle.Id,
                    Position=new Vector3(exit.X,exit.Y,exit.Z),Yaw=exit.Yaw});
            }
            if(command.Action==S4VehicleAction.Enter)
            {
                liveSession.Player.Avatar.ServerMovementAllowed=false;work.RequiredCharacterWrites.Add(work.Actor);
            }
            if(command.Action==S4VehicleAction.Issue)work.S4Vehicles.ExplicitRestores.Add(vehicle.Id);
            if(result.WorkId==work.Operation)
            {
                var pending=work.Realm.Vehicles.Work.Single(w=>w.Id==result.WorkId);
                if(!s4VehicleWork.TryGetValue(pending.Id,out var continuity))
                {
                    continuity=new S4VehicleWorkContinuity{Id=pending.Id,Actor=work.Actor,Body=actor.BodyId,Session=identity.SessionId,Peer=identity.SenderClientId,
                        Vehicle=vehicle.Id,Tool=pending.ToolId,Since=pending.StartedSimulationMilliseconds,LastSample=pending.StartedSimulationMilliseconds,
                        ActorPosition=p,VehiclePosition=new Vector3(vehicle.Pose.X,vehicle.Pose.Y,vehicle.Pose.Z),LockRevision=vehicle.LockRevision,
                        DamageRevision=liveSession.ExternalDamageRevision,Roll=S4VehicleRollOnce(work.Operation),Location=vehicle.Location,
                        NeedsTechnician=pending.Kind!=S4VehicleWorkKind.Hack};s4VehicleWork.Add(pending.Id,continuity);
                }
            }
            work.Message=result.Message;work.Detail["vehicle"]=new JObject{["id"]=vehicle.Id.ToString("D"),["work"]=result.WorkId.ToString("D"),["success"]=result.Success};
            return true;
        }
        static S4VehicleCommand ParseS4VehicleCommand(JObject args)
        {
            var fields=new HashSet<string>(new[]{"command","vehicle","item","part","work","subject","slot","station","seat","millilitres","rights","payment","restoreSlots"},StringComparer.Ordinal);
            if(args.Properties().Any(p=>!fields.Contains(p.Name)))throw new InvalidOperationException("S4_VEHICLE_UNKNOWN_INTENT_FIELD");
            var command=new S4VehicleCommand{Action=S3Enum<S4VehicleAction>(args,"command"),VehicleId=S3Id(args,"vehicle"),
                ItemId=S3Id(args,"item",true),PartId=S3Id(args,"part",true),WorkId=S3Id(args,"work",true),SubjectId=S3Id(args,"subject",true),
                SlotId=(string)args["slot"]??"",StationId=(string)args["station"]??"",SeatIndex=(int?)args["seat"]??0,Millilitres=(int?)args["millilitres"]??0,
                Rights=(S4VehicleRight)((int?)args["rights"]??0),Payment=args["payment"]==null?S4VehiclePayment.Materials:S3Enum<S4VehiclePayment>(args,"payment"),
                RestoreSlots=(args["restoreSlots"] as JArray)?.Select(x=>(string)x).ToList()??new List<string>()};
            ValidateS4VehicleCommandFields(args,command);return command;
        }
        S4VehicleContext BuildS4VehicleContext(S3Work work,S4VehicleCommand command,bool reserve,out Session liveSession,out S4VehicleDriverIdentity identity)
        {
            var actor=work.Characters[work.Actor];liveSession=work.Sessions.SingleOrDefault(s=>s.Character==work.Actor);
            if(liveSession?.Player==null||!TryS4LiveIdentity(liveSession.Player.OwnerClientId,out identity,out var current)||!ReferenceEquals(current,liveSession)||identity.BodyId!=actor.BodyId)
                throw new InvalidOperationException("S4_VEHICLE_ADMISSION_BODY_FENCE");
            var vehicle=work.Realm.Vehicles.Vehicles.SingleOrDefault(v=>v.Id==command.VehicleId)??throw new InvalidOperationException("S4_VEHICLE_NOT_FOUND");
            if(reserve)StageS4VehicleBoundary(work,vehicle.Id);
            long simulation=work.S4Vehicles.Samples.TryGetValue(vehicle.Id,out var sample)?sample.Observation.SimulationMilliseconds:S4VehicleNow;
            var p=liveSession.Player.transform.position;
            var context=new S4VehicleContext{ServerId=worldId,ActorId=work.Actor,BodyId=actor.BodyId,RuntimeEpoch=s4VehicleEpoch,
                UnixSeconds=work.Now,SimulationMilliseconds=simulation,LastCombatUnixSeconds=Math.Max(0,actor.CombatUntilUnixSeconds-120),
                ActorPose=S4VehicleRules.PoseFromPhysics(p.x,p.y,p.z,liveSession.Player.transform.eulerAngles.y),Conscious=true,
                // «Техник с навыком ремонта»: существующий authoritative RepairXp, без отдельной лицензии.
                Technician=S2Skills.Level(actor.Skills.RepairXp)>0,Vehicle=sample?.Observation,ReservedItemIds=S4VehicleReservedItems(work,work.Actor,command.WorkId)};
            var tool=actor.Items.SingleOrDefault(i=>i.Id==command.ItemId);
            if(command.Action==S4VehicleAction.CompleteWork&&s4VehicleWork.TryGetValue(command.WorkId,out var currentWork))tool=actor.Items.SingleOrDefault(i=>i.Id==currentWork.Tool);
            if(tool!=null)context.ToolQuality=Mathf.Clamp(tool.H/Math.Max(.01f,tool.M),.01f,1);
            if(command.Action==S4VehicleAction.Exit&&reserve)
            {
                context.ExitPose=ReserveS4VehicleExit(work,work.Actor,vehicle.Id,false)??throw new InvalidOperationException("S4_VEHICLE_NO_SAFE_EXIT");context.ExitSpaceApproved=true;
            }
            if(command.Action==S4VehicleAction.Issue)
            {context.Reservation=ReserveS4VehicleIssue(work,vehicle,command.StationId,reserve);context.Reservation.SimulationMilliseconds=simulation;}
            if(command.Action==S4VehicleAction.CompleteWork)
            {
                if(!s4VehicleWork.TryGetValue(command.WorkId,out var continuity)||continuity.Interrupted||continuity.Actor!=work.Actor||continuity.Body!=actor.BodyId||
                    continuity.Session!=identity.SessionId||continuity.Peer!=identity.SenderClientId||simulation-continuity.LastSample>250)
                    throw new InvalidOperationException("S4_VEHICLE_WORK_INTERRUPTED");
                context.ActiveWorkId=continuity.Id;context.ContinuousWorkSinceSimulationMilliseconds=continuity.Since;
                context.HackRoll=continuity.Roll;
            }
<<<<<<< work/s4-staged/CompositionNext/source-03/conflicts/5922f842032b638c/ours.cs
            var result=S4VehicleRules.ApplyIntent(work.Realm.Vehicles,work.Realm.Society,work.Characters,work.Operation,command,context,S4VehicleSettingsFor(work.Realm),SocietySettings(work.Realm,work.Characters));
            if(command.Action==S4VehicleAction.Exit)
            {
                var exit=context.ExitPose;work.S4Vehicles.Exits.Add(new S4VehicleExit{Character=work.Actor,Body=actor.BodyId,Vehicle=vehicle.Id,
                    Position=new Vector3(exit.X,exit.Y,exit.Z),Yaw=exit.Yaw});
            }
            if(command.Action==S4VehicleAction.Enter)
            {
                // Пешее управление блокируется на commit/projection; Capsule выключит только post-ACK replica.
                liveSession.Player.Avatar.ServerMovementAllowed=false;
                work.RequiredCharacterWrites.Add(work.Actor);
            }
            if(command.Action==S4VehicleAction.Issue)work.S4Vehicles.ExplicitRestores.Add(vehicle.Id);
            if(result.WorkId==work.Operation)
            {
                var pending=work.Realm.Vehicles.Work.Single(w=>w.Id==result.WorkId);
                if(!s4VehicleWork.TryGetValue(pending.Id,out var continuity))
                {
                    continuity=new S4VehicleWorkContinuity{Id=pending.Id,Actor=work.Actor,Body=actor.BodyId,Session=identity.SessionId,Peer=identity.SenderClientId,
                        Vehicle=vehicle.Id,Tool=pending.ToolId,Since=pending.StartedSimulationMilliseconds,LastSample=pending.StartedSimulationMilliseconds,
                        ActorPosition=p,VehiclePosition=new Vector3(vehicle.Pose.X,vehicle.Pose.Y,vehicle.Pose.Z),LockRevision=vehicle.LockRevision,
                        DamageRevision=liveSession.ExternalDamageRevision,Roll=S4VehicleRollOnce(work.Operation),Location=vehicle.Location,
                        NeedsTechnician=pending.Kind!=S4VehicleWorkKind.Hack};s4VehicleWork.Add(pending.Id,continuity);
                }
            }
            work.Message=result.Message;work.Detail["vehicle"]=new JObject{["id"]=vehicle.Id.ToString("D"),["work"]=result.WorkId.ToString("D"),["success"]=result.Success};
            return true;
=======
            return context;
>>>>>>> work/s4-staged/CompositionNext/source-03/conflicts/5922f842032b638c/theirs.cs
        }
        HashSet<Guid> S4VehicleReservedItems(S3Work work,Guid actor,Guid ownWork)
        {
            var ids=new HashSet<Guid>();
            foreach(var job in work.Realm.Vehicles.Work.Where(w=>w.ActorId==actor&&w.Id!=ownWork))if(job.ToolId!=Guid.Empty)ids.Add(job.ToolId);
            var live=work.Sessions.FirstOrDefault(s=>s.Character==actor);
            if(live?.SurvivalJob!=null&&live.SurvivalJob.Item!=Guid.Empty)ids.Add(live.SurvivalJob.Item);
            if(work.Characters[actor].Craft!=null)foreach(var item in work.Characters[actor].Items)ids.Add(item.Id);
            return ids;
        }
        double S4VehicleRollOnce(Guid operation)
        {
            if(s4VehicleOperationRolls.TryGetValue(operation,out double chosen))return chosen;
            if(s4VehicleOperationRolls.Count>=1024)throw new InvalidOperationException("S4_VEHICLE_UNRESOLVED_RANDOM_BACKLOG");
            var bytes=new byte[8];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);
            chosen=(BitConverter.ToUInt64(bytes,0)>>11)*(1d/9007199254740992d);s4VehicleOperationRolls.Add(operation,chosen);return chosen;
        }
        void StepS4VehicleWorkContinuity()
        {
            long now=S4VehicleNow;
            foreach(var entry in s4VehicleWork.Values)
            {
                if(entry.Interrupted)continue;
                bool valid=s4VehicleSessions.TryGetValue(entry.Actor,out var session)&&session.Player!=null&&
                    TryS4LiveIdentity(session.Player.OwnerClientId,out var identity,out _)&&identity.BodyId==entry.Body&&identity.SessionId==entry.Session&&identity.SenderClientId==entry.Peer&&
                    session.ExternalDamageRevision==entry.DamageRevision&&session.State.Items.Any(i=>i.Id==entry.Tool&&i.Quantity>0)&&
                    (!entry.NeedsTechnician||S2Skills.Level(session.State.Skills.RepairXp)>0)&&
                    (session.Player.transform.position-entry.ActorPosition).sqrMagnitude<=.15f*.15f&&
                    s4VehicleIndex.TryGetValue(entry.Vehicle,out var vehicle)&&vehicle.LockRevision==entry.LockRevision&&vehicle.Location==entry.Location&&
                    S4VehicleWorkPositionContinuous(entry,vehicle)&&
                    !vehicle.Seats.Any(s=>s.CharacterId!=Guid.Empty)&&now>=entry.LastSample&&now-entry.LastSample<=250;
                if(!valid){entry.Interrupted=true;continue;}
                entry.LastSample=now;
            }
        }
        bool S4VehicleWorkPositionContinuous(S4VehicleWorkContinuity entry,S4Vehicle vehicle)
        {
            if(vehicle.Location==S4VehicleLocation.World)
                return s4LiveVehicles.TryGetValue(entry.Vehicle,out var rig)&&(rig.Body.position-entry.VehiclePosition).sqrMagnitude<=.15f*.15f;
            if(vehicle.Location!=S4VehicleLocation.Workshop)return false;
            // Сохраняемый остов на настоящем server workshop station: мотор в гараже не создаётся.
            var station=s4VehicleSettings.Stations.SingleOrDefault(s=>s.Id==vehicle.StationId&&s.Workshop);
            var position=new Vector3(vehicle.Pose.X,vehicle.Pose.Y,vehicle.Pose.Z);
            return station!=null&&(position-entry.VehiclePosition).sqrMagnitude<=.15f*.15f&&s4VehicleStreaming.IsCollisionReady(position,2);
        }
        S4VehicleSpaceReservation ReserveS4VehicleIssue(S3Work work,S4Vehicle vehicle,string stationId,bool reserve=true)
        {
            var settings=S4VehicleRequestSettings(work);
            var content=s4VehicleContent.Resolve(vehicle.ModelId);content.Validate(settings.Models.Single(m=>m.Id==vehicle.ModelId));
            var category=settings.Models.Single(m=>m.Id==vehicle.ModelId).Category;
            var station=settings.Stations.SingleOrDefault(s=>s.Id==stationId)??throw new InvalidOperationException("S4_VEHICLE_STATION_NOT_AUTHORED");
            var actor=work.Characters[work.Actor];Physics.SyncTransforms();
            for(int ring=0;ring<4;ring++)for(int sector=0;sector<8;sector++)
            {
                float radians=sector*45*Mathf.Deg2Rad;var near=new Vector3(station.Position.X+Mathf.Sin(radians)*ring*4,station.Position.Y,station.Position.Z+Mathf.Cos(radians)*ring*4);
                if(!s4VehicleStreaming.IsCollisionReady(near,content.IssueHalfExtents.magnitude+2))continue;
                Vector3 origin;
                if(category==S4VehicleCategory.Boat)
                {
                    if(!s4VehicleContent.TrySampleWater(near,out var water)||!water.HasWater)continue;
                    origin=new Vector3(near.x,water.SurfaceY-content.DraftMetres,near.z);
                }
                else
                {
                    if(!Physics.Raycast(near+Vector3.up*5,Vector3.down,out var support,12,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)||support.normal.y<.9f)continue;
                    origin=new Vector3(near.x,support.point.y+.1f,near.z);
                }
                Vector3 center=origin+Vector3.up*content.IssueCenterY;
                if(actor.NlrZones.Any(z=>z.ExpiresUnixSeconds>work.Now&&Vector3.Distance(origin,new Vector3(z.X,z.Y,z.Z))<300))continue;
                if(Physics.OverlapBox(center,content.IssueHalfExtents,Quaternion.Euler(0,station.Position.Yaw,0),Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore).Length!=0)continue;
                if(reserve)
                {
                    var reservation=new GameObject("Резерв выдачи транспорта S4");reservation.transform.SetPositionAndRotation(center,Quaternion.Euler(0,station.Position.Yaw,0));
                    var box=reservation.AddComponent<BoxCollider>();box.size=content.IssueHalfExtents*2;work.Reservations.Add(reservation);Physics.SyncTransforms();
                }
                return new S4VehicleSpaceReservation{Id=work.Operation,ServerId=worldId,VehicleId=vehicle.Id,RuntimeEpoch=s4VehicleEpoch,StationId=stationId,
                    SimulationMilliseconds=S4VehicleNow,Pose=S4VehicleRules.PoseFromPhysics(origin.x,origin.y,origin.z,station.Position.Yaw),GeometryClear=true,EnvironmentAllowed=true,NlrAllowed=true};
            }
            throw new InvalidOperationException("S4_VEHICLE_ISSUE_SPACE_OCCUPIED");
        }
        JObject ProjectS4VehicleCargo(Session session,Guid vehicleId)
        {
            if(session?.Player==null||!TryS4LiveIdentity(session.Player.OwnerClientId,out _,out _))throw new InvalidOperationException("S4_VEHICLE_CARGO_ADMISSION");
            var vehicle=s3Realm.Vehicles.Vehicles.Single(v=>v.Id==vehicleId);
            if(!s4LiveVehicles.TryGetValue(vehicleId,out var live)||live.Latest==null||live.Latest.Observation.SpeedMetersPerSecond!=0||vehicle.EngineOn||
                (session.Player.transform.position-live.Object.transform.position).sqrMagnitude>s4VehicleSettings.InteractionMeters*s4VehicleSettings.InteractionMeters||
                (S4VehicleRules.Rights(vehicle,s3Realm.Society,session.Character)&S4VehicleRight.Cargo)==0||vehicle.Lock==S4VehicleLock.Locked)
                throw new InvalidOperationException("S4_VEHICLE_CARGO_ACCESS");
            // Только инициатору, через штатный guarded view; не NetworkVariable.
            return new JObject{["vehicle"]=vehicle.Id.ToString("D"),["cargo"]=JArray.FromObject(vehicle.Cargo),
                ["parts"]=JArray.FromObject(s3Realm.Vehicles.Parts.Where(p=>p.HolderId==vehicle.Id&&p.Location==S4VehiclePartLocation.Cargo)),["grams"]=S4VehicleRules.CargoGrams(s3Realm.Vehicles,vehicle)};
        }
    }
}
