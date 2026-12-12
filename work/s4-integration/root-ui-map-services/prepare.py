from pathlib import Path
import hashlib,json

ROOT=Path('/Users/vokinsilok/DevGame'); HERE=Path(__file__).parent
base='apps/unity/DevGame/Assets/DevGame/S1/'
rows=[]
def load(relative):
    p=base+relative; data=(ROOT/p).read_bytes(); q=HERE/'before'/p;q.parent.mkdir(parents=True,exist_ok=True);q.write_bytes(data)
    rows.append({'path':p,'before':hashlib.sha256(data).hexdigest()});return data.decode()
def one(s,a,b):
    assert s.count(a)==1,repr(a[:120]);return s.replace(a,b)
def save(s):
    p=HERE/'proposed'/rows[-1]['path'];p.parent.mkdir(parents=True,exist_ok=True);p.write_text(s);rows[-1]['after']=hashlib.sha256(p.read_bytes()).hexdigest()

s=load('Runtime/S4WorldServicesContent.cs')
s=one(s,'[Serializable] sealed class View { public string Schema, Revision; public Anchor[] Anchors; public Zone[] SafeZones; public Territory[] Territories; }', '''[Serializable] public sealed class MapPlace
        {
            public string Id, Name, MapVisibility; public Vector3 GroundAnchor; public Bounds PhysicalBounds;
        }
        [Serializable] sealed class MapSurface { public Vector2 Origin; public float TileMeters; public int Columns, Rows; }
        [Serializable] sealed class View { public string Schema, Revision; public Anchor[] Anchors; public Zone[] SafeZones; public Territory[] Territories; public MapSurface Surface; public MapPlace[] Places; }
        MapPlace[] places; Vector4 mapBounds;''')
s=one(s,'            var hubs = new HashSet<string>', '''            var surface=view.Surface;
            if(surface==null||!float.IsFinite(surface.Origin.x)||!float.IsFinite(surface.Origin.y)||!float.IsFinite(surface.TileMeters)||surface.TileMeters<=0||surface.Columns<1||surface.Columns>256||surface.Rows<1||surface.Rows>256)
                throw new InvalidDataException("S4_WORLD_MAP_BOUNDS");
            mapBounds=new Vector4(surface.Origin.x,surface.Origin.x+surface.TileMeters*surface.Columns,surface.Origin.y,surface.Origin.y+surface.TileMeters*surface.Rows);
            if(!float.IsFinite(mapBounds.y)||!float.IsFinite(mapBounds.w)||mapBounds.y<=mapBounds.x||mapBounds.w<=mapBounds.z||view.Places==null||view.Places.Length!=24||view.Places.Select(p=>p?.Id).Distinct(StringComparer.Ordinal).Count()!=24||
                view.Places.Any(p=>p==null||string.IsNullOrWhiteSpace(p.Id)||string.IsNullOrWhiteSpace(p.Name)||!Finite(p.GroundAnchor)||!Finite(p.PhysicalBounds.center)||!Finite(p.PhysicalBounds.size)||p.PhysicalBounds.size.x<=0||p.PhysicalBounds.size.z<=0||
                    p.GroundAnchor.x<mapBounds.x||p.GroundAnchor.x>mapBounds.y||p.GroundAnchor.z<mapBounds.z||p.GroundAnchor.z>mapBounds.w||p.MapVisibility!="immediate"&&p.MapVisibility!="discovered"))
                throw new InvalidDataException("S4_WORLD_MAP_PLACES");
            places=view.Places.Select(p=>new MapPlace{Id=p.Id,Name=p.Name,MapVisibility=p.MapVisibility,GroundAnchor=p.GroundAnchor,PhysicalBounds=p.PhysicalBounds}).ToArray();
            var hubs = new HashSet<string>''')
s=one(s,'        public S4WorldContentAdoption Adoption(Guid operation)', '''        public Vector4 ReadMapBounds() { Ready(); return mapBounds; }
        public IReadOnlyList<MapPlace> ReadMapPlaces(ISet<string> discovered)
        {
            Ready(); return Array.AsReadOnly(places.Where(p=>p.MapVisibility=="immediate"||discovered!=null&&discovered.Contains(p.Id)).Select(p=>new MapPlace{Id=p.Id,Name=p.Name,MapVisibility=p.MapVisibility,GroundAnchor=p.GroundAnchor,PhysicalBounds=p.PhysicalBounds}).ToArray());
        }
        public string[] DiscoverMapPlaces(Vector3 position)
        {
            Ready(); if(!Finite(position))return Array.Empty<string>();
            return places.Where(p=>p.MapVisibility=="discovered"&&position.x>=p.PhysicalBounds.min.x-20&&position.x<=p.PhysicalBounds.max.x+20&&position.z>=p.PhysicalBounds.min.z-20&&position.z<=p.PhysicalBounds.max.z+20&&
                position.y>=p.PhysicalBounds.min.y-5&&position.y<=p.PhysicalBounds.max.y+30).Select(p=>p.Id).ToArray();
        }
        public S4WorldContentAdoption Adoption(Guid operation)''')
save(s)

s=load('Server/S4WorldServicesServer.cs')
s=one(s,'        void ProjectS4WorldContent(S3Work work)', '''        bool S4HubTraderKnown(S3Realm realm,Guid trader)
        { return S4WorldEnabled&&s4Services!=null&&s4Services.Matches(realm.Administration.WorldContent)&&s4Services.ReadServices().Any(s=>s.Kind=="trader"&&s.Trader(worldId)==trader); }
        void DiscoverS4MapPlaces(S3Realm realm,Guid actor,ExpeditionState captured)
        {
            // Вызывается при подготовке immutable world frame, по захваченной сервером позиции.
            // Изменённый society входит в тот же durable batch; клиент не выбирает discovered ID.
            if(!S4WorldEnabled||s4Services==null||captured==null||captured.CharacterId!=actor||realm.Storage.Visits.Any(v=>v.CharacterId==actor))return;
            foreach(string id in s4Services.DiscoverMapPlaces(new Vector3(captured.X,captured.Y,captured.Z)))S3SocietyRules.DiscoverArea(realm.Society,actor,id);
        }
        JObject S4WorldContentSummary(S3Realm realm)=>new JObject { ["revision"] = S4Content.Revision, ["manifest"] = S4Content.ManifestSha256,
            ["adopted"] = s4Services.Matches(realm.Administration.WorldContent), ["services"] = s4Services.ReadServices().Count, ["territories"] = s4Services.ReadTerritories().Count,
            ["administration_revision"] = realm.Administration.Revision };
        void ProjectS4WorldContent(S3Work work)''')
a='''            work.Detail["world_content"] = new JObject { ["revision"] = S4Content.Revision, ["manifest"] = S4Content.ManifestSha256,
                ["adopted"] = s4Services.Matches(work.Realm.Administration.WorldContent), ["services"] = s4Services.ReadServices().Count, ["territories"] = s4Services.ReadTerritories().Count,
                ["administration_revision"] = work.Realm.Administration.Revision };'''
s=one(s,a,'            work.Detail["world_content"] = S4WorldContentSummary(work.Realm);')
save(s)

s=load('Server/S4ZoneClimateAdministrationServer.cs')
s=one(s,'bool IsS4WorldEdit(string action)=>action=="admin-change"||','bool IsS4WorldEdit(string action)=>action=="admin-world-content-adopt"||action=="admin-change"||')
save(s)

s=load('Server/S4DurableWorldFramesServer.cs')
s=one(s,'edit:r=>{foreach(var s in group)if(interrupted.TryGetValue(s.Character,out var job)&&job.BunkerId!=Guid.Empty)EditS3JobReservation(r,job,false);},',
'''edit:r=>{foreach(var s in group){DiscoverS4MapPlaces(r,s.Character,sources[s.Character]);if(interrupted.TryGetValue(s.Character,out var job)&&job.BunkerId!=Guid.Empty)EditS3JobReservation(r,job,false);}},''')
save(s)

s=load('Server/S3ProjectionServer.cs')
s=one(s,'                var traders=realm.Economy.Traders.Where(t=>t.Id==S3MainTrader||t.Id==S3BackupTrader||', '                var traders=realm.Economy.Traders.Where(t=>S4HubTraderKnown(realm,t.Id)||t.Id==S3MainTrader||t.Id==S3BackupTrader||')
s=one(s,'                // Render geometry for this exact visited instance only, including the bounded evacuation grace.', '''                var nearGuides=visiblePoints.Where(p=>p.Kind==S3StorageAccessKind.Guide&&conscious&&S3AtPoint(self,p,visit,room,roomAccess)).Select(p=>p.Id).ToHashSet(StringComparer.Ordinal);
                S3ProjectionPage(reply,"guideRoutes",storageSettings.Routes.Where(r=>r.SourceIds.Any(nearGuides.Contains)).SelectMany(r=>r.SourceIds.Where(nearGuides.Contains).SelectMany(source=>r.Destinations.Select(d=>new{Route=r,Point=source,Destination=d}))),r=>new JObject{
                    ["id"]=r.Route.Id,["point"]=r.Point,["destination"]=r.Destination.Id,["title"]=S4HubName(r.Destination.Id),["price"]=r.Route.FixedPrice},budget);
                // Render geometry for this exact visited instance only, including the bounded evacuation grace.''')
s=one(s,'            result["places"]=new JArray{new JObject{["name"]="Застава",', '''            if(S4WorldEnabled&&s4Services!=null)
            {
                var bounds=s4Services.ReadMapBounds();result["bounds"]=new JObject{["minX"]=bounds.x,["maxX"]=bounds.y,["minZ"]=bounds.z,["maxZ"]=bounds.w};
                var discovered=new System.Collections.Generic.HashSet<string>(own?.DiscoveredAreas??new System.Collections.Generic.List<string>(),StringComparer.Ordinal);
                result["places"]=new JArray(s4Services.ReadMapPlaces(discovered).Select(p=>new JObject{["id"]=p.Id,["name"]=S3ProjectionText(p.Name,100),["x"]=p.GroundAnchor.x,["z"]=p.GroundAnchor.z}));
                if(S4CharacterSpace(actor)!=S4InterestIndex.Surface)result["members"]=new JArray();
                return result;
            }
            result["places"]=new JArray{new JObject{["name"]="Застава",''')
s=one(s,'var online=sessions.Values.Where(s=>members.Contains(s.Character)&&', 'var online=sessions.Values.Where(s=>(!S4WorldEnabled||S4CharacterSpace(s.Character)==S4InterestIndex.Surface)&&members.Contains(s.Character)&&')
s=one(s,'            if(S4WorldEnabled&&(rights&S3WorldPermission.World)!=0)reply["worldOperator"]=ProjectS4ZoneClimateOperator(realm);', '''            if(S4WorldEnabled&&(rights&S3WorldPermission.World)!=0)reply["worldOperator"]=ProjectS4ZoneClimateOperator(realm);
            if(S4WorldEnabled&&(rights&(S3WorldPermission.World|S3WorldPermission.Content))==(S3WorldPermission.World|S3WorldPermission.Content))reply["worldContent"]=S4WorldContentSummary(realm);
            else reply["worldContent"]=new JObject();''')
s=one(s,'        static string S3PointName(S3StorageAccessPoint point)', '''        static string S4HubName(string id)
        {switch(id){case "zastava":case "main":return "Застава";case "depot":return "Депо";case "station":return "Станция";case "backup":return "Запасной лагерь";default:return id;}}
        static string S3PointName(S3StorageAccessPoint point)''')
s=one(s,'            switch(point.Id){case "storage-main":', '            switch(point.Id){case "storage-depot":return "Хранилище Депо";case "storage-station":return "Хранилище Станции";case "guide-depot":return "Проводник Депо";case "guide-station":return "Проводник Станции";case "storage-main":')
save(s)

s=load('Runtime/S3Hud.cs')
s=one(s,'(pending.Action=="admin-change"||pending.Action=="admin-world-profile"', '(pending.Action=="admin-world-content-adopt"||pending.Action=="admin-change"||pending.Action=="admin-world-profile"')
s=one(s,'            WorldOperatorView(rights);', '            WorldContentAdministration(settings,rights);\n            WorldOperatorView(rights);')
s=one(s,'        static string WorldEventText(string value)', '''        void WorldContentAdministration(JToken settings,int rights)
        {
            var content=V(view,"worldContent") as JObject;
            if((rights&12)!=12||content==null||content.Count==0||!Fold("admin-world-content","Службы и территории карты"))return;
            GUILayout.Label("Поселения: 3 · службы: "+I(content,"services")+" · территории: "+I(content,"territories")+". "+(B(content,"adopted")?"Текущий пакет уже применён.":"Новый пакет ожидает применения."),body);
            if(B(content,"adopted"))return;
            GUILayout.Label("Применение добавляет службы поселений и определения территорий. Существующие запасы, деньги и владельцы сохраняются.",small);
            string reason=Field("world-content-reason","Основание применения пакета","",256);
            long revision=N(settings,"revision");bool current=revision==N(content,"administration_revision")&&S(content,"manifest").Length==64;
            bool confirm=Check("world-content-confirm:"+S(content,"manifest")+":"+revision,"Подтверждаю применение пакета карты");
            if(Button("world-content-adopt","Применить службы и территории",current&&confirm&&reason.Trim().Length>=3))
                Request("admin-world-content-adopt",new JObject{["manifest"]=S(content,"manifest"),["revision"]=revision,["reason"]=reason.Trim()});
        }
        static string WorldEventText(string value)''')
s=one(s,'                if(Button("travel-backup",', '''                foreach(var route in Rows("guideRoutes"))if(Button("guide-route:"+S(route,"point")+":"+S(route,"id")+":"+S(route,"destination"),"К проводнику: "+S(route,"title")+" · "+Money(N(route,"price"))))
                    Store("Travel",new JObject{["point"]=S(route,"point"),["route"]=S(route,"id"),["destination"]=S(route,"destination")});
                if(Button("travel-backup",''')
s=one(s,'                string text=Field("note-text","Текст заметки","",160),x=Field("note-x","По горизонтали · от −100 до 100","0",16),z=Field("note-z","По вертикали · от −40 до 440","0",16);', '''                var bounds=MapBounds();
                string text=Field("note-text","Текст заметки","",160),x=Field("note-x","По горизонтали · "+bounds.x.ToString("G",CultureInfo.InvariantCulture)+"…"+bounds.y.ToString("G",CultureInfo.InvariantCulture),"0",16),z=Field("note-z","По вертикали · "+bounds.z.ToString("G",CultureInfo.InvariantCulture)+"…"+bounds.w.ToString("G",CultureInfo.InvariantCulture),"0",16);''')
s=one(s,'Coordinate(x,-100,100,out var px)&&Coordinate(z,-40,440,out var pz)','Coordinate(x,bounds.x,bounds.y,out var px)&&Coordinate(z,bounds.z,bounds.w,out var pz)')
s=one(s,'            Rect content=new Rect(rect.x+10,rect.y+10,rect.width-20,rect.height-20);Vector2 roadA=Project(content,0,0),roadB=Project(content,0,400);Line(roadA,roadB,new Color(.45f,.42f,.30f),3);', '''            Rect content=new Rect(rect.x+10,rect.y+10,rect.width-20,rect.height-20);
            if(V(V(view,"map"),"bounds")==null){Vector2 roadA=Project(content,0,0),roadB=Project(content,0,400);Line(roadA,roadB,new Color(.45f,.42f,.30f),3);}''')
s=one(s,'        static Vector2 Project(Rect rect,float x,float z)=>new Vector2(rect.x+Mathf.InverseLerp(-100,100,x)*rect.width,rect.y+(1-Mathf.InverseLerp(-40,440,z))*rect.height);', '''        Vector4 MapBounds()
        {
            var b=V(V(view,"map"),"bounds");if(b==null)return new Vector4(-100,100,-40,440);
            var result=new Vector4(F(b,"minX"),F(b,"maxX"),F(b,"minZ"),F(b,"maxZ"));
            return float.IsFinite(result.x)&&float.IsFinite(result.y)&&float.IsFinite(result.z)&&float.IsFinite(result.w)&&result.y>result.x&&result.w>result.z?result:new Vector4(-100,100,-40,440);
        }
        Vector2 Project(Rect rect,float x,float z){var b=MapBounds();return new Vector2(rect.x+Mathf.InverseLerp(b.x,b.y,x)*rect.width,rect.y+(1-Mathf.InverseLerp(b.z,b.w,z))*rect.height);}''')
s=one(s,'            if(x< -100||x>100||z< -40||z>440)return;var p=Project(rect,x,z);','            var bounds=MapBounds();if(x<bounds.x||x>bounds.y||z<bounds.z||z>bounds.w)return;var p=Project(rect,x,z);')
save(s)
(HERE/'MANIFEST.json').write_text(json.dumps({'purpose':'Playable public map, durable discovery, hub traders/guides and explicit content adoption UI','files':rows},indent=2)+'\n')
print(json.dumps({'staged':len(rows),'bytes':sum((HERE/'proposed'/r['path']).stat().st_size for r in rows)}))
