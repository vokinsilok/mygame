from pathlib import Path
root=Path(__file__).parent
base='apps/unity/DevGame/Assets/DevGame/S1/'
def edit(suffix,fn):
 p=root/'proposed'/base/suffix;p.write_text(fn((root/'frozen-baselines'/base/suffix).read_text()))
def replace(t,a,b):
 if a not in t:raise ValueError(a[:120])
 return t.replace(a,b)
def life(t):
 t=replace(t,'    public sealed class S2Corpse\n','    public enum S2CorpseSpace : byte { Unknown=0, Surface=1, Room=2 }\n    public sealed class S2Corpse\n')
 t=replace(t,'public const int Format=3;','public const int Format=4;\n        public static bool SupportsFormat(int value)=>value>=1&&value<=Format;\n        public S2CorpseSpace Space {get;}\n        public Guid WorldId {get;}\n        public Guid RoomId {get;}\n        public bool HasKnownSpace=>Space!=S2CorpseSpace.Unknown;')
 t=replace(t,'int appearance=0,int skinTone=0,int hair=0){Appearance=appearance;', 'int appearance=0,int skinTone=0,int hair=0,S2CorpseSpace space=S2CorpseSpace.Unknown,Guid worldId=default,Guid roomId=default){Space=space;WorldId=worldId;RoomId=roomId;Appearance=appearance;')
 t=replace(t,'            // Тот же граф предметов/слотов, без живой физиологии и обязательного комплекта.', '''            if(!Enum.IsDefined(typeof(S2CorpseSpace),Space)||Space==S2CorpseSpace.Unknown&&(WorldId!=Guid.Empty||RoomId!=Guid.Empty)||Space!=S2CorpseSpace.Unknown&&WorldId==Guid.Empty||Space==S2CorpseSpace.Surface&&RoomId!=Guid.Empty||Space==S2CorpseSpace.Room&&RoomId==Guid.Empty)throw new InvalidDataException("S2_CORPSE_SPACE");
            // Тот же граф предметов/слотов, без живой физиологии и обязательного комплекта.''')
 t=replace(t,'        internal static List<S1InventoryItem> Tree', '''        // Неизменяемые копии сохраняют UID, состояние предметов, исходное время смерти и TTL.
        public S2Corpse WithSpace(Guid worldId,Guid roomId)
        {
            var result=new S2Corpse(Id,OwnerCharacterId,BodyId,DeathOperationId,DeathUnixSeconds,X,Y,Z,items.Select(i=>i.Copy()).ToList(),Appearance,SkinTone,Hair,roomId==Guid.Empty?S2CorpseSpace.Surface:S2CorpseSpace.Room,worldId,roomId);result.Validate();return result;
        }
        public S2Corpse WithPosition(float x,float y,float z)
        {
            var result=new S2Corpse(Id,OwnerCharacterId,BodyId,DeathOperationId,DeathUnixSeconds,x,y,z,items.Select(i=>i.Copy()).ToList(),Appearance,SkinTone,Hair,Space,WorldId,RoomId);result.Validate();return result;
        }
        internal static List<S1InventoryItem> Tree''')
 t=replace(t,'source.Validate();receiver.Validate();if(S2LifeRules.Utc(utc)', 'source.Validate();receiver.Validate();if(!source.HasKnownSpace)throw new InvalidOperationException("Пространство старого тела ещё не подтверждено администратором мира");if(S2LifeRules.Utc(utc)')
 t=replace(t,'source.Appearance,source.SkinTone,source.Hair);s.Validate();', 'source.Appearance,source.SkinTone,source.Hair,source.Space,source.WorldId,source.RoomId);s.Validate();')
 t=replace(t,'w.Write((byte)i.ChamberState);}w.Flush();', 'w.Write((byte)i.ChamberState);}w.Write((byte)Space);w.Write(WorldId.ToByteArray());w.Write(RoomId.ToByteArray());w.Flush();')
 t=replace(t,'if(format!=1&&format!=2&&format!=Format)', 'if(!SupportsFormat(format))')
 t=replace(t,'list.Add(item);}if(s.Position!=s.Length)', 'list.Add(item);}var space=format>=4?(S2CorpseSpace)r.ReadByte():S2CorpseSpace.Unknown;Guid world=format>=4?IdFrom(r):Guid.Empty,room=format>=4?IdFrom(r):Guid.Empty;if(s.Position!=s.Length)')
 t=replace(t,'list,appearance,skin,hair);result.Validate();', 'list,appearance,skin,hair,space,world,room);result.Validate();')
 return t
edit('Runtime/S2Life.cs',life)
def survival(t):
 t=replace(t,'            var kind = (S2Action)action;','''            var kind = (S2Action)action;
            // Сохранённый результат обыска читается до изменяемых ограничений входа, управления и пространства.
            if(kind==S2Action.LootCorpse){
                if(s.Busy||HasQueuedCombat(s)||op==Guid.Empty||Time.realtimeSinceStartupAsDouble<s.NextIntent)return;
                s.NextIntent=Time.realtimeSinceStartupAsDouble+.12;
                _=FinishSurvival(s,new S2ActionJob{Operation=op,Request=op,Action=kind,Item=uid,Target=target,Part=(S2BodyPart)bodyPart,Result=S1InventoryCatalog.DeterministicId(op,"result"),Position=player.transform.position,ExternalDamageRevision=s.ExternalDamageRevision});return;
            }''')
 t=replace(t,'                ExpeditionState next = s.State.Copy(); Capture(s, next); string message = "Сохранено";','                if(job.Action==S2Action.LootCorpse)RequireNewCorpseLootIntent(s);\n                ExpeditionState next = s.State.Copy(); Capture(s, next); string message = "Сохранено";')
 t=replace(t,'            if(!s3Ready){var saved=await CommitWorldDurableAsync(raw,lifetime.Token);', '            if(!s3Ready){raw=await PrepareRestoreCorpseScope(raw,proposal.Character);var saved=await CommitWorldDurableAsync(raw,lifetime.Token);')
 return t
edit('Server/S2SurvivalServer.cs',survival)
def events(t):
 t=replace(t,'var request=new WorldTransaction(raw.ServerId,raw.ActorCharacterId,raw.OperationId,writes,entities,raw.Result,raw.OptionalResourceMutation,raw.OptionalIdentityWrite);','''var request=PrepareCorpseScopes(new WorldTransaction(raw.ServerId,raw.ActorCharacterId,raw.OperationId,writes,entities,raw.Result,raw.OptionalResourceMutation,raw.OptionalIdentityWrite),baseline.Storage,work.Characters);''')
 return t
edit('Server/S3EventsServer.cs',events)
def world(t):
 t=replace(t,'            public List<Guid> OfflineLocks=new List<Guid>();', '            public List<Guid> OfflineLocks=new List<Guid>();\n            public List<Guid> CorpseLocks=new List<Guid>();')
 t=replace(t,'foreach(var id in work.OfflineLocks)stockActorLocks.Remove(id);', 'foreach(var id in work.OfflineLocks)stockActorLocks.Remove(id);foreach(var id in work.CorpseLocks)busyEntities.Remove(id);')
 t=replace(t,'var request=new WorldTransaction(worldId,work.Actor,work.Operation,characterWrites,entities,receipt,resourceMutation);','var request=PrepareCorpseScopes(new WorldTransaction(worldId,work.Actor,work.Operation,characterWrites,entities,receipt,resourceMutation),s3Realm.Storage,work.Characters);')
 t=replace(t,'            await RefreshS4VehicleCorpsesAfterAck(work);','            await RefreshS4VehicleCorpsesAfterAck(work);\n            await RefreshResolvedCorpses(work);')
 t=replace(t,'if(action=="admin-reveal")replay["detail"]', 'if(action=="admin-corpse-scope-resolve")await RefreshResolvedCorpse(S3Id(S3Args(request),"corpse"));if(action=="admin-reveal")replay["detail"]')
 return t
edit('Server/S3WorldServer.cs',world)
def commands(t):
 t=replace(t,'            if(ApplyS4VehicleIntent(work,action,args))return false;', '''            if(ApplyS4VehicleIntent(work,action,args))return false;
            if(action=="admin-corpse-scope-view"){ProjectCorpseScopeAdministration(work,args);return true;}
            if(action=="admin-corpse-scope-resolve"){await ResolveLegacyCorpseScope(work,args);return false;}''')
 return t
edit('Server/S3CommandsServer.cs',commands)
def host(t):
 return replace(t,'if(row.FormatVersion!=S2Corpse.Format)throw new InvalidDataException("S4_CUSTODY_CORPSE_FORMAT");var corpse=S2Corpse.Decode(row.Payload);','var corpse=DecodeStoredCorpse(row);')
edit('Server/S4WorldHostServer.cs',host)
def projection(t):
 start=t.index('            if(S4WorldEnabled)\n');end=t.index('            var utc=DateTimeOffset.UtcNow;',start);t=t[:start]+t[end:]
 t=replace(t,'Select(x=>S2Corpse.Decode(x.Payload))','Select(DecodeStoredCorpse)')
 t=replace(t,'visible.Where(c=>(new Vector3(c.X,c.Y,c.Z)-position).sqrMagnitude<140*140)','visible.Where(c=>SameCorpseSpace(c,s3Realm?.Storage,s.Character)&&(new Vector3(c.X,c.Y,c.Z)-position).sqrMagnitude<140*140)')
 return t
edit('Server/S2ProjectionServer.cs',projection)
def persistence(t):
 t=replace(t,'var body=S2Corpse.Decode(record.Payload);if(body.Id!=record.EntityId)throw new InvalidOperationException("S2_CORPSE_ID");','var body=DecodeStoredCorpse(record);')
 t=replace(t,'new EntityWrite(body.Id,"corpse",record.Version,S2Corpse.Format,record.Payload,true,record.ExpiresAt)','new EntityWrite(body.Id,"corpse",record.Version,record.FormatVersion,record.Payload,true,record.ExpiresAt)')
 t=replace(t,'            if(S4WorldEnabled&&!target.HasValue)throw new InvalidOperationException("S4_CORPSE_SPACE_MIGRATION_REQUIRED");','''            if(!target.HasValue){
                if(!Guid.TryParse(corpseId,out var id)||!corpses.TryGetValue(id,out var record))throw new InvalidOperationException("Тело недоступно");
                var body=DecodeStoredCorpse(record);RequireCorpseAccess(s,record,body);inventory=body.Items;
            }''')
 start=t.index('        async Task LootCorpse(')
 t=t[:start]+'''        async Task LootCorpse(Session s,S2ActionJob job,ExpeditionState current)
        {
            // FinishSurvival прочитал сохранённый результат операции до входа в этот метод.
            RequireNewCorpseLootIntent(s);
            await s3Lane.WaitAsync(lifetime.Token);
            Guid locked=Guid.Empty;
            try{
                RequireNewCorpseLootIntent(s);
                var utc=DateTimeOffset.UtcNow;
                var nearby=corpses.Values.Where(r=>!r.Tombstone&&r.ExpiresAt>utc).Select(r=>new{Record=r,Body=DecodeStoredCorpse(r)})
                    .Where(v=>SameCorpseSpace(v.Body,s3Realm?.Storage,s.Character)&&Vector3.Distance(s.Player.transform.position,new Vector3(v.Body.X,v.Body.Y,v.Body.Z))<=2.5f)
                    .OrderBy(v=>Vector3.SqrMagnitude(s.Player.transform.position-new Vector3(v.Body.X,v.Body.Y,v.Body.Z)));
                var chosen=nearby.FirstOrDefault(v=>job.Item==Guid.Empty||v.Body.Items.Any(i=>i.Id==job.Item&&i.ParentId==Guid.Empty));
                if(chosen==null)throw new InvalidOperationException("Нет доступного тела или предмета в вашем пространстве. Старому телу может требоваться подтверждение пространства администратором мира");
                if(!busyEntities.Add(chosen.Body.Id))throw new InvalidOperationException("Тело занято");locked=chosen.Body.Id;
                var fresh=await store.ReadEntityAsync(worldId,locked,lifetime.Token);if(fresh==null)throw new InvalidOperationException("Тело исчезло");
                var body=DecodeStoredCorpse(fresh);RequireCorpseAccess(s,fresh,body);
                corpses[body.Id]=fresh;
                if(job.Item==Guid.Empty){SendItemInspection(s,body.Id.ToString("D"),body.Items);return;}
                var proposal=S2Corpse.ProposeLoot(body,current,job.Item,DateTimeOffset.UtcNow);
                WorldResourceMutation mutation=null;var resource=await store.LoadResourceAsync(worldId,FieldKey,lifetime.Token);
                if(resource!=null&&resource.State==WorldResourceState.Owned&&proposal.Receiver.Items.Any(i=>i.Id==resource.ItemId)&&!current.Items.Any(i=>i.Id==resource.ItemId))mutation=WorldResourceMutation.TransferOwnership(FieldKey,resource.Generation,resource.ItemId,body.OwnerCharacterId,s.Character);
                RequireCorpseAccess(s,fresh,body);
                if(s.State.BodyId!=current.BodyId)throw new InvalidOperationException("Тело персонажа изменилось");
                var request=new WorldTransaction(worldId,s.Character,job.Operation,new[]{new CharacterWrite(s.Character,s.Version,ExpeditionState.Format,proposal.Receiver.Encode())},new[]{new EntityWrite(body.Id,"corpse",fresh.Version,S2Corpse.Format,proposal.Source.Encode(),false,fresh.ExpiresAt)},SurvivalReceipt(job,"Предмет взят с тела"),mutation);
                var result=await CommitWorldDurableAsync(request,lifetime.Token);
                AcceptSurvivor(s,proposal.Receiver,result.Characters[0].Version,"Предмет взят с тела");
                corpses[body.Id]=await store.ReadEntityAsync(worldId,body.Id,lifetime.Token);if(mutation!=null){field=await store.LoadResourceAsync(worldId,FieldKey,lifetime.Token);BroadcastField();}
            }finally{if(locked!=Guid.Empty)busyEntities.Remove(locked);s3Lane.Release();}
        }
    }
}
'''
 return t
edit('Server/S2PersistenceServer.cs',persistence)
def hud(t):
 t=replace(t,'        JObject anonymousAuthor;','        JObject anonymousAuthor,corpseScopePage;\n        string unresolvedCorpse="",resolvedCorpseRoom="";')
 t=replace(t,'view=new JObject();anonymousAuthor=null;', 'view=new JObject();anonymousAuthor=null;corpseScopePage=null;unresolvedCorpse=resolvedCorpseRoom="";')
 t=replace(t,'                    if(completed?.Action=="admin-reveal")anonymousAuthor=detail?["anonymous_author"] as JObject;', '''                    if(completed?.Action=="admin-reveal")anonymousAuthor=detail?["anonymous_author"] as JObject;
                    if(completed?.Action=="admin-corpse-scope-view")corpseScopePage=detail?["corpseScope"] as JObject;
                    if(completed?.Action=="admin-corpse-scope-resolve"){corpseScopePage=null;unresolvedCorpse="";}
                    if((I(V(view,"settings"),"rights")&4)==0){corpseScopePage=null;unresolvedCorpse=resolvedCorpseRoom="";}''')
 t=replace(t,'            ownerProfile=null;ownerProfileScope="";', '            ownerProfile=null;ownerProfileScope="";corpseScopePage=null;unresolvedCorpse=resolvedCorpseRoom="";')
 t=replace(t,'            if((rights&16)==0)anonymousAuthor=null;', '            CorpseScopeAdministration(settings,rights);\n            if((rights&16)==0)anonymousAuthor=null;')
 marker='        void Administration()\n'
 method='''        void CorpseScopeAdministration(JToken settings,int rights)
        {
            if((rights&4)==0){corpseScopePage=null;return;}
            if(!Fold("admin-corpse-space","Исходное пространство старого тела"))return;
            GUILayout.Label("Подтверждайте только установленное исходное пространство смерти. Текущее место владельца и совпадение координат не доказывают его. Вещи и срок исчезновения сохраняются.",body);
            if(Button("corpse-scope-first","Загрузить первые страницы"))Request("admin-corpse-scope-view",new JObject{["afterCorpses"]="",["afterRooms"]=""});
            if(corpseScopePage==null)return;
            var corpse=Choose(Rows(corpseScopePage,"corpses"),ref unresolvedCorpse,c=>S(c,"id")+" · смерть "+Date(N(c,"death")),"corpse-scope-body");
            string nextBody=S(corpseScopePage,"nextCorpses");
            if(nextBody.Length>0&&Button("corpse-scope-next-bodies","Следующие тела"))Request("admin-corpse-scope-view",new JObject{["afterCorpses"]=nextBody,["afterRooms"]=S(corpseScopePage,"afterRooms")});
            if(!checks.ContainsKey("corpse-scope-surface"))checks["corpse-scope-surface"]=true;
            bool surface=Check("corpse-scope-surface","Исходное пространство — поверхность");
            JObject room=null;
            if(!surface){
                room=Choose(Rows(corpseScopePage,"rooms"),ref resolvedCorpseRoom,r=>S(r,"title")+(B(r,"closed")?" · закрыто":""),"corpse-scope-room");
                string nextRoom=S(corpseScopePage,"nextRooms");
                if(nextRoom.Length>0&&Button("corpse-scope-next-rooms","Следующие помещения"))Request("admin-corpse-scope-view",new JObject{["afterCorpses"]=S(corpseScopePage,"afterCorpses"),["afterRooms"]=nextRoom});
            }
            if(corpse==null){GUILayout.Label("На этой странице нет старых тел с неизвестным пространством.",body);return;}
            GUILayout.Label("Тело v"+N(corpse,"version")+" · XYZ "+S(corpse,"x")+", "+S(corpse,"y")+", "+S(corpse,"z")+" · исчезнет "+Date(N(corpse,"expires")),body);
            string reason=Field("corpse-scope-reason","Основание и источник подтверждения исходного пространства","",256);
            string destination=surface?"Surface":room==null?"":S(room,"id");
            bool current=N(settings,"revision")==N(corpseScopePage,"revision");
            if(!current)GUILayout.Label("Настройки мира изменились. Загрузите страницу заново перед подтверждением.",body);
            bool confirmed=Check("corpse-scope-confirm:"+S(corpse,"id")+":"+N(corpse,"version")+":"+destination+":"+N(settings,"revision"),"Подтверждаю установленное исходное пространство и запись основания в аудит");
            if(Button("corpse-scope-resolve","Подтвердить пространство тела",current&&confirmed&&destination.Length>0&&reason.Trim().Length>=3))
                Request("admin-corpse-scope-resolve",new JObject{["corpse"]=S(corpse,"id"),["version"]=N(corpse,"version"),["revision"]=N(settings,"revision"),["space"]=surface?"Surface":"Room",["room"]=surface?"":destination,["reason"]=reason.Trim()});
        }
'''
 t=replace(t,marker,method+marker)
 return t
edit('Runtime/S3Hud.cs',hud)
def vehicle(t):
 start='''                var placed=new S2Corpse(corpse.Id,corpse.OwnerCharacterId,corpse.BodyId,corpse.DeathOperationId,corpse.DeathUnixSeconds,
                    death.X,death.Y,death.Z,corpse.Items.Select(i=>i.Copy()).ToList(),corpse.Appearance,corpse.SkinTone,corpse.Hair);'''
 t=replace(t,start,'                var placed=corpse.WithPosition(death.X,death.Y,death.Z);')
 t=replace(t,'new EntityWrite(entity.EntityId,entity.Kind,entity.ExpectedVersion,entity.FormatVersion,placed.Encode()', 'new EntityWrite(entity.EntityId,entity.Kind,entity.ExpectedVersion,S2Corpse.Format,placed.Encode()')
 return t
edit('Server/S4VehicleTransactionsServer.cs',vehicle)
