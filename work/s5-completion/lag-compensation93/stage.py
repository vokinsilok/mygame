from pathlib import Path
import hashlib,json
D=Path(__file__).parent
def replace(s,a,b):
 assert s.count(a)==1,(a[:120],s.count(a))
 return s.replace(a,b)

s=(D/'before/S1Dedicated.cs').read_text()
s=replace(s,'public float Age; public Guid Operation','public float Age; public double PlayerRewindSeconds; public readonly Dictionary<Collider,S5RewoundPlayerHit> PlayerHitPoses=new Dictionary<Collider,S5RewoundPlayerHit>(); public Guid Operation')
s=replace(s,'StepProjectiles();}', 'SyncS5PlayerQueries();StepProjectiles();}')
s=replace(s,'_ = ResolveExpeditionIntent(s,player,player.OwnerClientId,s.Authority,id,kind,aim,pendingAtEntry);', '''double receivedAt=Time.realtimeSinceStartupAsDouble;
            ulong serverRtt=kind==ExpeditionAction.Fire?game.Network.NetworkConfig.NetworkTransport.GetCurrentRtt(player.OwnerClientId):0;
            _ = ResolveExpeditionIntent(s,player,player.OwnerClientId,s.Authority,id,kind,aim,pendingAtEntry,receivedAt,serverRtt);''')
s=replace(s,'Vector3 aim,PendingAction pendingAtEntry)\n','Vector3 aim,PendingAction pendingAtEntry,double fireReceivedAt,ulong fireRttMilliseconds)\n')
s=replace(s,'Execute(s,id,kind,aim,receiptChecked:true);','Execute(s,id,kind,aim,receiptChecked:true,fireReceivedAt:fireReceivedAt,fireRttMilliseconds:fireRttMilliseconds);')
s=replace(s,'ulong? expectedDamageRevision=null)\n','ulong? expectedDamageRevision=null,double fireReceivedAt=double.NaN,ulong fireRttMilliseconds=0)\n')
s=replace(s,'Shoot(shotOrigin,shotAim,current.CharacterId,operation,shotProtected,shotProfile,current.BodyId);','Shoot(shotOrigin,shotAim,current.CharacterId,operation,shotProtected,shotProfile,current.BodyId,S5BallisticHistory.RewindSeconds(fireRttMilliseconds,fireReceivedAt,Time.realtimeSinceStartupAsDouble));')
s=replace(s,'S3WeaponProfile profile,Guid shooterBody)\n','S3WeaponProfile profile,Guid shooterBody,double playerRewindSeconds)\n')
s=replace(s,'Profile=profile });','Profile=profile,PlayerRewindSeconds=playerRewindSeconds });')
s=replace(s,'TraceS5Launch(operation,origin,aim);','TraceS5Launch(operation,origin,aim,playerRewindSeconds);')
(D/'proposed/S1Dedicated.cs').write_text(s)

s=(D/'before/S5PlayerBallisticsServer.cs').read_text()
s=replace(s,'void TraceS5Launch(Guid operation,Vector3 origin,Vector3 aim)','void TraceS5Launch(Guid operation,Vector3 origin,Vector3 aim,double rewindSeconds)')
s=replace(s,'["dz"]=aim.z}', '["dz"]=aim.z,["rewind_seconds"]=rewindSeconds}')
s=replace(s,'            var target=player==null?null:sessions.Values.FirstOrDefault(v=>v.Player==player);',
'''            var target=player==null?null:sessions.Values.FirstOrDefault(v=>v.Player==player);
            S5RewoundPlayerHit historical=null;if(hit.collider!=null)round.PlayerHitPoses.TryGetValue(hit.collider,out historical);''')
s=replace(s,'["shooterProtected"]=round.ShooterProtectedAtAttack,["queryBodies"]=s5PlayerQueries.Count}',
'''["shooterProtected"]=round.ShooterProtectedAtAttack,["queryBodies"]=s5PlayerQueries.Count,["rewind_seconds"]=round.PlayerRewindSeconds,
                ["historical_target"]=historical!=null,["historical_server_time"]=historical==null?0:historical.Pose.At,["historical_protected"]=historical!=null&&historical.Pose.Protected}''')
s=replace(s,'public Quaternion Rotation;\n','public Quaternion Rotation;\n            public readonly S5BallisticHistory History=new S5BallisticHistory();\n')
s=replace(s,'readonly Dictionary<Session,S5PlayerQueryBinding> s5PlayerQueries=', '''sealed class S5RewoundPlayerHit
        {
            public Session Session;public Guid Body;public S5BallisticPose Pose;
        }
        struct S5RewindRestore
        {
            public S5PlayerQueryBinding Binding;public Vector3 Position,Scale,Center;public Quaternion Rotation;public float Radius,Height;public bool Enabled;
        }
        readonly List<S5RewindRestore> s5RewindRestores=new List<S5RewindRestore>(32);
        readonly Dictionary<Session,S5PlayerQueryBinding> s5PlayerQueries=''')
s=replace(s,'            if(changed)s4BallisticSyncedFrame=-1;', '''            double sampledAt=Time.realtimeSinceStartupAsDouble;
            foreach(var binding in s5PlayerQueries.Values)
            {
                string space=S4CharacterSpace(binding.Session.Character);
                if(!S5PlayerQueryBound(binding,space)){binding.History.Clear();continue;}
                var shape=binding.Shape;
                binding.History.Record(new S5BallisticPose{At=sampledAt,Position=binding.Player.transform.position,Rotation=binding.Player.transform.rotation,
                    Scale=binding.Player.transform.lossyScale,Center=shape.center,Radius=shape.radius,Height=shape.height,Space=space,
                    RestoreFrame=binding.Player.Avatar.RestoreDiagnostics.snapshotFrame,Protected=S4PlayerProtected(binding.Player.transform.position,space)});
            }
            if(changed)s4BallisticSyncedFrame=-1;''')
s=replace(s,'        void AddS5PlayerQueryHits(', '''        void BeginS5PlayerRewind(Round round,Vector3 origin,Vector3 direction,float distance)
        {
            if(s5RewindRestores.Count!=0)throw new InvalidOperationException("S5_PLAYER_QUERY_BINDING");
            round.PlayerHitPoses.Clear();
            if(round.PlayerRewindSeconds<=0||round.PlayerRewindSeconds>S5BallisticHistory.MaximumRewindSeconds)return;
            double now=Time.realtimeSinceStartupAsDouble,at=now-round.PlayerRewindSeconds;
            var ray=new Ray(origin,direction);
            foreach(var binding in s5PlayerQueries.Values)
            {
                // The authoritative muzzle is current: never rewind the shooter into their own outgoing bullet.
                if(binding.Session.Character==round.Shooter||!S5PlayerQueryBound(binding,round.Space)||!binding.History.TrySample(at,now,out var pose)||pose.Space!=round.Space)continue;
                var bounds=pose.Bounds;var currentBounds=binding.Shape.bounds;
                bool historicalCandidate=bounds.Contains(origin)||bounds.IntersectRay(ray,out float near)&&near<=distance;
                bool currentCandidate=currentBounds.Contains(origin)||currentBounds.IntersectRay(ray,out float currentNear)&&currentNear<=distance;
                if(!historicalCandidate&&!currentCandidate)continue;
                if(s5RewindRestores.Count>=512)throw new InvalidOperationException("S4_BALLISTIC_QUERY_BUDGET");
                var shape=binding.Shape;var node=shape.transform;
                s5RewindRestores.Add(new S5RewindRestore{Binding=binding,Position=node.localPosition,Rotation=node.localRotation,Scale=node.localScale,
                    Center=shape.center,Radius=shape.radius,Height=shape.height,Enabled=shape.enabled});
                // A current-only intersection must not become a second chance against a historical miss.
                if(!historicalCandidate){shape.enabled=false;continue;}
                // Only the query trigger moves. CharacterController, player, render, seats and durable pose stay current.
                node.SetPositionAndRotation(pose.Position,pose.Rotation);shape.center=pose.Center;shape.radius=pose.Radius;shape.height=pose.Height;
                round.PlayerHitPoses.Add(shape,new S5RewoundPlayerHit{Session=binding.Session,Body=binding.Body,Pose=pose});
            }
            if(s5RewindRestores.Count!=0)Physics.SyncTransforms();
        }
        void EndS5PlayerRewind()
        {
            bool changed=s5RewindRestores.Count!=0;
            foreach(var saved in s5RewindRestores)
            {
                var shape=saved.Binding.Shape;if(shape==null)throw new InvalidOperationException("S5_PLAYER_QUERY_BINDING");
                shape.transform.localPosition=saved.Position;shape.transform.localRotation=saved.Rotation;shape.transform.localScale=saved.Scale;
                shape.center=saved.Center;shape.radius=saved.Radius;shape.height=saved.Height;shape.enabled=saved.Enabled;
            }
            s5RewindRestores.Clear();if(changed)Physics.SyncTransforms();
        }
        bool S5HistoricalPlayerPart(Round round,RaycastHit hit,Session victim,out S2BodyPart part,out bool protectedAtQuery)
        {
            part=default;protectedAtQuery=false;
            if(hit.collider==null||!round.PlayerHitPoses.TryGetValue(hit.collider,out var historical))return false;
            if(!ReferenceEquals(historical.Session,victim)||historical.Body!=victim.State.BodyId||historical.Pose.Space!=round.Space||
                !s5PlayerQueries.TryGetValue(victim,out var binding)||binding.Shape!=hit.collider||!S5PlayerQueryBound(binding,round.Space))
                throw new InvalidOperationException("S5_PLAYER_QUERY_BINDING");
            part=HitLocalPart(historical.Pose.LocalToWorld.inverse.MultiplyPoint3x4(hit.point),historical.Pose.Height);
            protectedAtQuery=historical.Pose.Protected;return true;
        }
        void AddS5PlayerQueryHits(''')
s=replace(s,'                int count=physics.Raycast(origin,direction,s5PlayerRayHits,','                BeginS5PlayerRewind(round,origin,direction,distance);\n                int count=physics.Raycast(origin,direction,s5PlayerRayHits,')
s=replace(s,'finally{Array.Clear(s5PlayerRayHits,0,s5PlayerRayHits.Length);Array.Clear(s5PlayerStartOverlaps,0,s5PlayerStartOverlaps.Length);}',
 '''finally{try{EndS5PlayerRewind();}finally{Array.Clear(s5PlayerRayHits,0,s5PlayerRayHits.Length);Array.Clear(s5PlayerStartOverlaps,0,s5PlayerStartOverlaps.Length);}}''')
s=replace(s,'        int s5PlayerQueryFrame=-1;', '''        readonly List<Session> s5PlayerLiveSessions=new List<Session>(1000),s5PlayerRetiredSessions=new List<Session>(1000);
        readonly HashSet<Session> s5PlayerLiveSet=new HashSet<Session>();
        int s5PlayerQueryFrame=-1;''')
s=replace(s,'bool changed=false;var live=sessions.Values.Where(S5PlayerQueryLive).ToArray();var liveSet=new HashSet<Session>(live);',
'''bool changed=false;var live=s5PlayerLiveSessions;var liveSet=s5PlayerLiveSet;live.Clear();liveSet.Clear();
            foreach(var session in sessions.Values)if(S5PlayerQueryLive(session)){live.Add(session);liveSet.Add(session);}''')
s=replace(s,'if(live.Length>S5MaximumPlayerQueries)','if(live.Count>S5MaximumPlayerQueries)')
a=s.index('            foreach(var pair in s5PlayerQueries.ToArray())');b=s.index('            foreach(var session in live)',a)
s=s[:a]+'''            s5PlayerRetiredSessions.Clear();
            foreach(var pair in s5PlayerQueries)
                if(!liveSet.Contains(pair.Key)||pair.Value.Player!=pair.Key.Player||pair.Value.Body!=pair.Key.State.BodyId||pair.Value.Shape==null)s5PlayerRetiredSessions.Add(pair.Key);
            foreach(var session in s5PlayerRetiredSessions)
            {
                var binding=s5PlayerQueries[session];if(binding.Shape!=null){binding.Shape.enabled=false;Destroy(binding.Shape.gameObject);}
                if(!ReferenceEquals(binding.Player,null))s5PlayerQueriesByPlayer.Remove(binding.Player);
                s5PlayerQueries.Remove(session);changed=true;
            }
'''+s[b:]
(D/'proposed/S5PlayerBallisticsServer.cs').write_text(s)

s=(D/'before/S2CombatServer.cs').read_text()
s=replace(s,'            var part=HitPart(player,hit.point,height);', '''            var part=HitPart(player,hit.point,height);
            if(S5HistoricalPlayerPart(round,hit,victim,out var historicalPart,out bool protectedAtQuery))
            {if(round.Shooter!=victim.Character&&protectedAtQuery)return true;part=historicalPart;}''')
s=replace(s,'            Vector3 local=player.transform.InverseTransformPoint(point);float fraction=', '''            return HitLocalPart(player.transform.InverseTransformPoint(point),height);
        }
        static S2BodyPart HitLocalPart(Vector3 local,float height)
        {
            float fraction=''')
(D/'proposed/S2CombatServer.cs').write_text(s)

H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
result={n:{'before':H(D/'before'/n),'proposed':H(p)} for p in (D/'proposed').iterdir() for n in [p.name] if (D/'before'/n).exists()}
(D/'STAGED.json').write_text(json.dumps({'status':'STAGED_OUTSIDE_ACTIVE_ASSETS_NOT_COMPILED_OR_RUNTIME_VERIFIED','files':result,'new':'S5BallisticHistory.cs','newSha256':H(D/'proposed/S5BallisticHistory.cs'),'durableOrProtocolChanges':False},indent=2)+'\n')
print(json.dumps({'staged':len(result)+1,'activeSourceChanged':False}))
