using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Reflection;
using System.Collections.Generic;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S4.Editor
{
    // Explicit two-stage, create-only repair. No InitializeOnLoad, scene regeneration, network or DB.
    public static class S4GarageGroundClipRepair78
    {
        public const string Repair = "Assets/DevGame/S4/OriginalWorld/original-002/Repairs/garage-ground-078-r2";
        public const string Runtime = Repair + "/manifest-runtime.json", Full = Repair + "/manifest-navigable.json";
        public const string Receipt = Repair + "/RECEIPT.json";
        const string Execution = "work/s4-integration/garage-ground-clip78-execution-r4";
        const string Census = Execution + "/PREFLIGHT.json", Preimage = Execution + "/ZoneWorld_S4.before.txt";
        const string Helper = "Assets/DevGame/S4/Editor/S4GarageGroundClipRepair78.cs";
        const string Inputs = "Assets/DevGame/S4/Editor/S4GarageGroundRepair78.inputs.json";
        const string Plan = "Assets/DevGame/S4/Editor/S4GarageGroundClipRepair78.plan.json";
        const string PlanSha = "32f3010b93d89ce28872fd542da708fb58225e57556776b8215167d8e5601f42";
        const string PreviousHelper = "Assets/DevGame/S4/Editor/S4GarageGroundRepair78.cs";
        const string PreviousHelperSha = "744fdca4d0ac1b124d615cf29b0d5cea7dcb85aa706defab113f898f7ea9738b";
        const string PreviousSourceArchive = "repo:work/s4-integration/garage-ground-clip78/S4GarageGroundRepair78.before.cs.txt";
        const string InputsSha = "dfe8436a648bcd0cd93e5a401b2439d706a13ac94316ec96c180dcb3bd852559";
        const string ScenePath = "Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity";
        const string SceneSha = "85ea558b915b3d781bb4cd5878f8b5d78c8ea32758cc492a48344d3254b2855f";
        const string BaseRuntime = S4WorldPolishRepair77.Runtime, BaseFull = S4WorldPolishRepair77.Full;
        const string RuntimeSha = "003021739da298c42c1afea758bbea21a2a36862d48b3f65e9db053811be350d";
        const string FullSha = "140057b56ac96b65618d3822c7fa2e0de1c7386870701b92747b931fd7c772d9";
        const string OldHelperSha = "24dca79763c4417378cdbbffa36c8fcafe87e76b7341f1ace8a6ac1641de744c";
        const string OldReceiptSha = "fef5a6221e65981317f434013ea1316f49c876c753ee140d5e898890aaa66756";
        const string Author = "Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity";
        const string AuthorSha = "f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4";
        const string GroundSource = "Assets/DevGame/S4/AuthoringInputs/world-v4/LegacyGround.prefab";
        const string GroundObjGuid = "27c4e9443ea04149ae881fdcf43683a6";
        const string GroundHierarchy = "legacy/1/LegacyGround/collision/ZastavaPump/Ground/Ground_LOD0/default/ZastavaPump/Ground/Ground_LOD0/default/preserved-source-collision";
        const float PlaneEpsilon = .00001f, NearPlaneEpsilon = .002f;
        static string Repo => Path.GetFullPath(Path.Combine(Application.dataPath, "../../../.."));
        static string Disk(string p) => p.StartsWith("repo:", StringComparison.Ordinal) ? Path.Combine(Repo, p.Substring(5)) : p.StartsWith("Assets/", StringComparison.Ordinal) ? Path.Combine(Application.dataPath, p.Substring(7)) : Path.Combine(Repo, p);
        static void Need(bool ok, string code) { if (!ok) throw new InvalidDataException("S4_GROUND78_" + code); }
        static string Digest(byte[] bytes) { using var h = SHA256.Create(); return string.Concat(h.ComputeHash(bytes).Select(b => b.ToString("x2"))); }
        static string Hash(string p) => Digest(File.ReadAllBytes(Disk(p)));
        static string Read(string p) => File.ReadAllText(Disk(p), Encoding.UTF8);
        static string SafeCode(Exception error)
        {
            if(error==null)return null;var pending=new Queue<Exception>();pending.Enqueue(error);int count=0;
            while(pending.Count>0&&count++<32){var e=pending.Dequeue();var match=Regex.Match(e.Message??"",@"\bS4_GROUND78_[A-Z0-9_]+\b");if(match.Success)return match.Value;if(e is AggregateException aggregate)foreach(var inner in aggregate.InnerExceptions)pending.Enqueue(inner);else if(e.InnerException!=null)pending.Enqueue(e.InnerException);var old=Regex.Match(e.Message??"",@"\bS4_POLISH77_[A-Z0-9_]+\b");if(old.Success)return "S4_GROUND78_UPSTREAM_"+old.Value;}
            return "S4_GROUND78_UNCLASSIFIED";
        }
        static void Create(string p, string text) { Directory.CreateDirectory(Path.GetDirectoryName(Disk(p))); using var f = new FileStream(Disk(p), FileMode.CreateNew, FileAccess.Write); var b = new UTF8Encoding(false).GetBytes(text); f.Write(b, 0, b.Length); }
        static void Json(string p, JObject v) => Create(p, v.ToString() + "\n");
        static JObject Vec(Vector3 v) => new JObject { ["x"] = v.x, ["y"] = v.y, ["z"] = v.z };
        static string NewVisual(JToken t) => Repair + "/Visual/" + (string)t["id"] + "-visual.unity";
        static string NewMesh(JToken t) => Repair + "/Meshes/" + (string)t["id"] + "-fill-and-seam.asset";
        static JObject Pin(string p) => new JObject { ["path"] = p, ["sha256"] = Hash(p), ["guid"] = p.StartsWith("Assets/", StringComparison.Ordinal) && !p.EndsWith(".meta", StringComparison.Ordinal) ? AssetDatabase.AssetPathToGUID(p) : "" };
        static void CheckPin(JToken p) { string path = (string)p["path"]; Need(Hash(path) == (string)p["sha256"], "INPUT_SHA:" + path); string g = (string)p["guid"]; Need(string.IsNullOrEmpty(g) || AssetDatabase.AssetPathToGUID(path) == g, "INPUT_GUID:" + path); }
                const string ContactReview="Assets/DevGame/S4/Editor/S4GarageGroundClipRepair78.contact-review.json";
        const string ContactReviewSha="c65d3738055d2e8fe6d6369ee41c59ec040855148efd05a4d69e179fd08e6d16";
        const string ContactReference="repo:work/s4-integration/garage-ground-clip78-execution-r3/PREFLIGHT.json";
        const string ContactReferenceSha="79441301112fa324ea81c6c4e5783c90c0302cc142116188c6039ce0c63e8323";
        static JObject LoadContactReview()
        {
            Need(Hash(ContactReview)==ContactReviewSha&&Hash(ContactReference)==ContactReferenceSha,"CONTACT_REVIEW_ROOTS");
            var doc=JObject.Parse(Read(ContactReview));
            Need((string)doc["schema"]=="devgame-ground78-intentional-soil-contact-review-v1"&&(string)doc["planSha256"]==PlanSha&&(string)doc["inputsSha256"]==InputsSha&&
                (string)doc["sourcePreflight"]==ContactReference&&(string)doc["sourcePreflightSha256"]==ContactReferenceSha&&(bool)doc["requiresActualAppearanceInspection"],"CONTACT_REVIEW_BINDING");
            foreach(var target in (JArray)doc["targets"])
            {
                CheckPin(target["visualScene"]);
                foreach(var row in (JArray)target["objects"])
                {
                    string path=(string)row["meshPath"];
                    Need(Hash(path)==(string)row["meshSha256"]&&Hash(path+".meta")== (string)row["meshMetaSha256"]&&AssetDatabase.AssetPathToGUID(path)==(string)row["meshGuid"],"CONTACT_REVIEW_SOURCE_MESH");
                    Need(new[]{"grass-root","shrub-root","tree-root","rock-soil-boundary","workshop-footing-boundary"}.Contains((string)row["role"])&&(int)row["coplanar"]==0,"CONTACT_REVIEW_ROLE");
                }
            }
            return doc;
        }
        static bool ReviewedSoilContact(JToken current,JToken approved)
        {
            if(current==null||approved==null||(bool)current["allowlistedGround"]||(int)current["coplanar"]!=0||(int)approved["coplanar"]!=0)return false;
            return (string)current["meshPath"]==(string)approved["meshPath"]&&(string)current["meshGuid"]==(string)approved["meshGuid"]&&
                (long)current["goFileId"]==(long)approved["goFileId"]&&(string)current["sourceName"]==(string)approved["sourceName"]&&
                (int)current["near"]==(int)approved["near"]&&(int)current["crossing"]==(int)approved["crossing"]&&
                (float)current["minDifference"]==(float)approved["minDifference"]&&(float)current["maxDifference"]==(float)approved["maxDifference"];
        }
        static JObject ReviewContacts(JToken target,JObject overlap)
        {
            var review=LoadContactReview();var row=((JArray)review["targets"]).Single(t=>(string)t["id"]==(string)target["id"]);
            Need(JToken.DeepEquals(row["visualScene"],target["visual"]),"CONTACT_REVIEW_SCENE_IDENTITY");
            var approved=(JArray)row["objects"];var contacts=(JArray)overlap["contactObjects"];int reviewed=0,reviewedPairs=0,unreviewed=0,controls=0;
            foreach(var contact in contacts)
            {
                var accepted=approved.SingleOrDefault(a=>(string)a["meshGuid"]==(string)contact["meshGuid"]&&(long)a["goFileId"]==(long)contact["goFileId"]);
                if(!ReviewedSoilContact(contact,accepted)){unreviewed++;continue;}
                reviewed++;reviewedPairs+=(int)contact["near"]+(int)contact["crossing"];
                // Exact-source classification only: unknown identity, changed source/name,
                // changed counts/depth or a coincident surface must remain blocked.
                foreach(string field in new[]{"meshGuid","goFileId","sourceName","coplanar","allowlistedGround","near","minDifference"})
                {
                    var invalid=(JObject)contact.DeepClone();
                    if(field=="meshGuid")invalid[field]="00000000000000000000000000000000";
                    else if(field=="goFileId")invalid[field]=(long)invalid[field]+1;
                    else if(field=="sourceName")invalid[field]="changed-source";
                    else if(field=="coplanar")invalid[field]=1;
                    else if(field=="allowlistedGround")invalid[field]=true;
                    else if(field=="minDifference")invalid[field]=(float)invalid[field]+1;
                    else invalid[field]=(int)invalid[field]+1;
                    Need(!ReviewedSoilContact(invalid,accepted),"CONTACT_REVIEW_NEGATIVE_CONTROL");controls++;
                }
            }
            unreviewed+=approved.Count-reviewed;
            overlap["rawRequiresReview"]=overlap["requiresReview"].DeepClone();
            overlap["contactReviewSha256"]=ContactReviewSha;overlap["reviewedIntentionalSoilContactObjects"]=reviewed;
            overlap["reviewedIntentionalSoilContactPairs"]=reviewedPairs;overlap["unreviewedContactObjects"]=unreviewed;
            overlap["classificationNegativeControls"]=controls;overlap["requiresActualAppearanceInspection"]=true;
            overlap["requiresReview"]=(int)overlap["coplanarPairs"]!=0||unreviewed!=0;
            return overlap;
        }

        static JObject LoadInputs(bool originalMain)
        {
            Need(Hash(Inputs) == InputsSha && Hash(BaseRuntime) == RuntimeSha && Hash(BaseFull) == FullSha && Hash(Author) == AuthorSha, "HARD_BASE_PINS");
            Need(Hash("Assets/DevGame/S4/Editor/S4WorldPolishRepair77.cs") == OldHelperSha && Hash(S4WorldPolishRepair77.Receipt) == OldReceiptSha, "HISTORICAL77_ROOTS");
            var input = JObject.Parse(Read(Inputs)); Need(((JArray)input["targets"]).Select(t => (string)t["id"]).SequenceEqual(new[] { "surface-15-15", "surface-16-15", "surface-15-16", "surface-16-16" }), "EXACT_FOUR_TARGETS");
            foreach (var p in (JArray)input["historical77"]) CheckPin(p);
            foreach (string key in new[] { "mainMeta", "sourceGround", "sourceGroundMeta", "sourceObj", "sourceObjMeta", "worldInputs", "material", "materialMeta", "shader", "author" }) CheckPin(input[key]);
            if (originalMain) CheckPin(input["main"]);
            foreach (var t in (JArray)input["targets"])
            {
                foreach (string key in new[] { "visual", "visualMeta", "collision", "collisionMeta", "support", "supportMeta" }) CheckPin(t[key]);
                foreach (var p in (JArray)t["groundAllowlist"]) { CheckPin(p); CheckPin(p["meta"]); }
            }
            Need(Hash(PreviousHelper)==PreviousHelperSha && Hash(Plan)==PlanSha,"CLIPPED_PLAN_ROOTS");
            Need(Hash(PreviousSourceArchive)=="f204766fbaf011c578dffa689235b60cfd61e29767895520c8f34864ad6fb1fe","PREVIOUS_SOURCE_ARCHIVE");
            var plan=JObject.Parse(Read(Plan));
            Need((string)plan["schema"]=="devgame-ground78-clipped-geometry-proposal-v1" && (string)plan["inputSha256"]==InputsSha && ((JArray)plan["unresolvedBoundarySegments"]).Count==0 && (bool)plan["existingRenderersUnchanged"] && (bool)plan["seamGeometryIsMeasuredBoundaryConnectionNotOffsetOrPlane"],"CLIPPED_PLAN_CONTRACT");
            Need(((JArray)plan["targets"]).Select(t=>(string)t["id"]).SequenceEqual(((JArray)input["targets"]).Select(t=>(string)t["id"])),"CLIPPED_PLAN_TARGETS");
            LoadContactReview();
            return input;
        }
        static void EditorGuard()
        {
            Need(Application.unityVersion == "6000.3.27f1" && !EditorApplication.isPlayingOrWillChangePlaymode, "EDITOR_VERSION_OR_PLAY");
            Need(!Environment.GetCommandLineArgs().Any(a => a == "--s1-server" || a == "--s1-client" || a == "--s3-synthetic-driver"), "NO_GAMEPLAY_ENTRY");
            for (int i = 0; i < SceneManager.sceneCount; i++) { var s = SceneManager.GetSceneAt(i); Need(!s.isDirty && ((s.rootCount == 0 && string.IsNullOrEmpty(s.path)) || s.path == ScenePath || s.path == S4WorldPolishRepair77.Repair + "/MeasurementScratch.unity"), "FOREIGN_OR_DIRTY_SCENE"); }
        }
        struct Triangle
        {
            public Vector3 A, B, C; public Vector2 Min, Max; public bool Ground;
            public string MeshPath, MeshGuid, SourceName; public int Index; public ulong GoFileId;
            public Triangle(Vector3 a, Vector3 b, Vector3 c, bool ground) { A = a; B = b; C = c; Ground = ground; Min = new Vector2(Mathf.Min(a.x,b.x,c.x),Mathf.Min(a.z,b.z,c.z)); Max = new Vector2(Mathf.Max(a.x,b.x,c.x),Mathf.Max(a.z,b.z,c.z)); MeshPath=null;MeshGuid=null;SourceName=null;Index=-1;GoFileId=0; }
            public float CrossY => Vector3.Cross(B-A,C-A).y;
            public float Y(Vector2 p) { float d = Cross2(XZ(B-A),XZ(C-A)); Need(Mathf.Abs(d) > .00000001f, "DEGENERATE_XZ"); float u = Cross2(p-XZ(A),XZ(C-A))/d, v = Cross2(XZ(B-A),p-XZ(A))/d; return A.y + (B.y-A.y)*u + (C.y-A.y)*v; }
        }
        static Vector2 XZ(Vector3 p) => new Vector2(p.x,p.z);
        static float Cross2(Vector2 a, Vector2 b) => a.x*b.y-a.y*b.x;
        static bool BoundsOverlap(Triangle a, Triangle b) => a.Min.x < b.Max.x && b.Min.x < a.Max.x && a.Min.y < b.Max.y && b.Min.y < a.Max.y;
        // Convex triangle intersection for bounded preflight only; no polygon subtraction or generated floor.
        static List<Vector2> Intersection(Triangle a, Triangle b)
        {
            var p = new List<Vector2> { XZ(a.A),XZ(a.B),XZ(a.C) }; var clip = new[] { XZ(b.A),XZ(b.B),XZ(b.C) };
            float sign = Mathf.Sign(Cross2(clip[1]-clip[0],clip[2]-clip[0]));
            for (int i=0; i<3 && p.Count>0; i++)
            {
                var next = new List<Vector2>(); Vector2 start=clip[i], edge=clip[(i+1)%3]-start, previous=p[p.Count-1]; float pd=Cross2(edge,previous-start)*sign;
                foreach (var current in p) { float cd=Cross2(edge,current-start)*sign; bool pi=pd>=0, ci=cd>=0; if(pi!=ci) next.Add(previous+(current-previous)*(pd/(pd-cd))); if(ci) next.Add(current); previous=current;pd=cd; } p=next;
            }
            return p;
        }
        static double Area(List<Vector2> p) { double a=0; for(int i=0;i<p.Count;i++)a+=(double)p[i].x*p[(i+1)%p.Count].y-(double)p[(i+1)%p.Count].x*p[i].y;return Math.Abs(a)*.5; }
        static bool Identity(Matrix4x4 m) { for(int i=0;i<16;i++)if(Mathf.Abs(m[i]-Matrix4x4.identity[i])> .000001f)return false;return true; }
        static List<Triangle> Triangles(Mesh mesh, Matrix4x4 matrix, bool ground, Bounds footprint, ulong goFileId=0,string sourceName=null)
        {
            Need(mesh != null && mesh.isReadable, "READABLE_MESH"); var v=mesh.vertices; var ix=mesh.triangles; var list=new List<Triangle>();string path=AssetDatabase.GetAssetPath(mesh),guid=AssetDatabase.AssetPathToGUID(path);
            for(int n=0;n<ix.Length;n+=3) { var t=new Triangle(matrix.MultiplyPoint3x4(v[ix[n]]),matrix.MultiplyPoint3x4(v[ix[n+1]]),matrix.MultiplyPoint3x4(v[ix[n+2]]),ground){Index=n/3,MeshPath=path,MeshGuid=guid,GoFileId=goFileId,SourceName=sourceName}; if(t.CrossY<=.00000001f || t.Max.x<footprint.min.x || t.Min.x>footprint.max.x || t.Max.y<footprint.min.z || t.Min.y>footprint.max.z)continue; list.Add(t); } return list;
        }
        static long Cell(int x,int z) => ((long)x<<32)^(uint)z;
        static IEnumerable<long> Cells(Triangle t) { for(int x=Mathf.FloorToInt(t.Min.x/4);x<=Mathf.FloorToInt(t.Max.x/4);x++)for(int z=Mathf.FloorToInt(t.Min.y/4);z<=Mathf.FloorToInt(t.Max.y/4);z++)yield return Cell(x,z); }
        static JObject OverlapCensus(List<Triangle> support, List<Triangle> visuals)
        {
            var grid=new Dictionary<long,List<int>>(); for(int i=0;i<visuals.Count;i++)foreach(long key in Cells(visuals[i])) { if(!grid.TryGetValue(key,out var list))grid[key]=list=new List<int>(); list.Add(i); }
            int pairs=0,coplanar=0,near=0,crossing=0,ambiguous=0,separated=0; double area=0; float closest=float.PositiveInfinity; var examples=new JArray();var objects=new Dictionary<string,JObject>(StringComparer.Ordinal);
            foreach(var a in support)
            {
                var candidates=new HashSet<int>(); foreach(long key in Cells(a))if(grid.TryGetValue(key,out var list))foreach(int i in list)candidates.Add(i);
                foreach(int i in candidates)
                {
                    var b=visuals[i];if(!BoundsOverlap(a,b))continue; Need(++pairs<=2000000,"PAIR_BUDGET");var poly=Intersection(a,b);double overlap=Area(poly);if(overlap<=.000001)continue;
                    float lo=float.PositiveInfinity,hi=float.NegativeInfinity;foreach(var p in poly){float d=b.Y(p)-a.Y(p);lo=Mathf.Min(lo,d);hi=Mathf.Max(hi,d);}
                    string kind;
                    if(Mathf.Max(Mathf.Abs(lo),Mathf.Abs(hi))<=PlaneEpsilon){coplanar++;area+=overlap;kind="coplanar";if(!b.Ground)ambiguous++;}
                    else if(lo < -PlaneEpsilon && hi > PlaneEpsilon){crossing++;kind="crossing";if(!b.Ground)ambiguous++;}
                    else if(Mathf.Min(Mathf.Abs(lo),Mathf.Abs(hi))<NearPlaneEpsilon){near++;kind="near-coplanar-or-touch";if(!b.Ground)ambiguous++;}
                    else{separated++;closest=Mathf.Min(closest,Mathf.Min(Mathf.Abs(lo),Mathf.Abs(hi)));continue;}
                    string objectKey=b.MeshGuid+":"+b.GoFileId;
                    if(!objects.TryGetValue(objectKey,out var contact)) {
                        contact=new JObject{["meshPath"]=b.MeshPath,["meshGuid"]=b.MeshGuid,["goFileId"]=b.GoFileId,["sourceName"]=b.SourceName,["allowlistedGround"]=b.Ground,
                            ["coplanar"]=0,["near"]=0,["crossing"]=0,["pairAreaNotUnion"]=0d,["minDifference"]=lo,["maxDifference"]=hi,["samples"]=new JArray()};objects.Add(objectKey,contact);
                    }
                    string counter=kind=="coplanar"?"coplanar":kind=="crossing"?"crossing":"near";
                    contact[counter]=(int)contact[counter]+1;contact["pairAreaNotUnion"]=(double)contact["pairAreaNotUnion"]+overlap;
                    contact["minDifference"]=Mathf.Min((float)contact["minDifference"],lo);contact["maxDifference"]=Mathf.Max((float)contact["maxDifference"],hi);
                    if(((JArray)contact["samples"]).Count<3)((JArray)contact["samples"]).Add(new JObject{["kind"]=kind,["fillTriangle"]=a.Index,["visualTriangle"]=b.Index,["area"]=overlap,["lo"]=lo,["hi"]=hi});
                    if(examples.Count<8)examples.Add(new JObject{["kind"]=kind,["allowlistedGround"]=b.Ground,["supportTriangleIndex"]=a.Index,["supportMeshPath"]=a.MeshPath,["supportMeshGuid"]=a.MeshGuid,["visualTriangleIndex"]=b.Index,["visualMeshPath"]=b.MeshPath,["visualMeshGuid"]=b.MeshGuid,["visualGoFileId"]=b.GoFileId,["overlapArea"]=overlap,["minDepthDifference"]=lo,["maxDepthDifference"]=hi});
                }
            }
            return new JObject{["candidatePairs"]=pairs,["coplanarPairAreaNotUnion"]=area,["coplanarPairs"]=coplanar,["nearCoplanarOrTouchPairs"]=near,["crossingPairs"]=crossing,["ambiguousNonGroundPairs"]=ambiguous,["separatedPairs"]=separated,["minimumSeparatedDepth"]=float.IsPositiveInfinity(closest)?JValue.CreateNull():new JValue(closest),["examples"]=examples,["contactObjects"]=new JArray(objects.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>p.Value)),["requiresReview"]=coplanar!=0||near!=0||crossing!=0||ambiguous!=0};
        }
        static float? Height(List<Triangle> tris, Vector2 p)
        {
            float? y=null;foreach(var t in tris){if(t.CrossY<=0||p.x<t.Min.x||p.x>t.Max.x||p.y<t.Min.y||p.y>t.Max.y)continue;var a=XZ(t.A);var b=XZ(t.B);var c=XZ(t.C);float d=Cross2(b-a,c-a);float u=Cross2(p-a,c-a)/d,v=Cross2(b-a,p-a)/d;if(u>=-.000001f&&v>=-.000001f&&u+v<=1.000001f){float h=t.Y(p);if(!y.HasValue||h>y.Value)y=h;}}return y;
        }
                static Vector3 V3(JToken a)
        {
            Need(a is JArray v&&v.Count==3,"PLAN_VECTOR3");
            var p=new Vector3((float)a[0],(float)a[1],(float)a[2]);
            Need(!float.IsNaN(p.x)&&!float.IsInfinity(p.x)&&!float.IsNaN(p.y)&&!float.IsInfinity(p.y)&&!float.IsNaN(p.z)&&!float.IsInfinity(p.z),"PLAN_FINITE");return p;
        }
        static Vector2 V2(JToken a)
        {
            Need(a is JArray v&&v.Count==2,"PLAN_VECTOR2");var p=new Vector2((float)a[0],(float)a[1]);
            Need(!float.IsNaN(p.x)&&!float.IsInfinity(p.x)&&!float.IsNaN(p.y)&&!float.IsInfinity(p.y),"PLAN_UV_FINITE");return p;
        }
        static Vector3 Weights(JToken a,int offset)
        {
            Need(a is JArray v&&v.Count==offset+3,"PLAN_BARYCENTRIC_FORMAT");
            var w=new Vector3((float)a[offset],(float)a[offset+1],(float)a[offset+2]);
            Need(w.x>=-.000001f&&w.y>=-.000001f&&w.z>=-.000001f&&w.x<=1.000001f&&w.y<=1.000001f&&w.z<=1.000001f&&Mathf.Abs(w.x+w.y+w.z-1)<.000001f,"PLAN_BARYCENTRIC_RANGE");return w;
        }
        sealed class SourceMesh
        {
            public readonly Vector3[] V,N;public readonly Vector2[] UV;public readonly int[] I;
            public SourceMesh(Mesh mesh){V=mesh.vertices;N=mesh.normals;UV=mesh.uv;I=mesh.triangles;}
        }
        static Vector3 Lift(SourceMesh mesh,int triangle,Vector3 w)
        {
            var ix=mesh.I;var v=mesh.V;Need(triangle>=0&&triangle<ix.Length/3,"PLAN_SOURCE_TRIANGLE");int n=triangle*3;
            return v[ix[n]]*w.x+v[ix[n+1]]*w.y+v[ix[n+2]]*w.z;
        }
        static JToken PlanTarget(JToken target)
        {
            Need(Hash(Plan)==PlanSha,"PLAN_SHA");var p=JObject.Parse(Read(Plan));
            return ((JArray)p["targets"]).Single(t=>(string)t["id"]==(string)target["id"]);
        }
        static Mesh BuildMesh(JToken target)
        {
            var plan=PlanTarget(target);Need(JToken.DeepEquals(plan["sourceSupportMesh"],target["support"]),"PLAN_EXACT_SUPPORT_PIN");
            var source=AssetDatabase.LoadAssetAtPath<Mesh>((string)target["support"]["path"]);Need(source!=null&&source.isReadable,"PLAN_SOURCE_READABLE");
            var fill=plan["fill"];var pos=(JArray)fill["positions"];var nn=(JArray)fill["normals"];var uu=(JArray)fill["uv0"];var provenance=(JArray)fill["sourceTriangleAndBarycentric"];var raw=(JArray)fill["triangles"];
            Need(pos.Count>0&&pos.Count<=10000&&pos.Count==nn.Count&&pos.Count==uu.Count&&pos.Count==provenance.Count&&raw.Count==pos.Count&&pos.Count%3==0,"PLAN_FILL_BUDGET");
            var vertices=new List<Vector3>();var normals=new List<Vector3>();var uv=new List<Vector2>();var indices=new List<int>();
            var sourceArrays=new SourceMesh(source);var sn=sourceArrays.N;var su=sourceArrays.UV;var si=sourceArrays.I;Need(sn.Length==source.vertexCount&&su.Length==source.vertexCount,"PLAN_SOURCE_ATTRIBUTES");
            for(int i=0;i<pos.Count;i++)
            {
                Need((int)raw[i]==i,"PLAN_FILL_SEQUENTIAL");var row=provenance[i];int tri=(int)row[0];var w=Weights(row,1);var actual=V3(pos[i]);
                Need(Vector3.Distance(actual,Lift(sourceArrays,tri,w))<.00002f,"PLAN_FILL_SOURCE_POSITION");
                int n=tri*3;var expectedN=(sn[si[n]]*w.x+sn[si[n+1]]*w.y+sn[si[n+2]]*w.z).normalized;
                var expectedUV=su[si[n]]*w.x+su[si[n+1]]*w.y+su[si[n+2]]*w.z;
                Need(Vector3.Distance(V3(nn[i]),expectedN)<.00002f&&Vector2.Distance(V2(uu[i]),expectedUV)<.00002f,"PLAN_FILL_SOURCE_ATTRIBUTES");
                vertices.Add(actual);normals.Add(V3(nn[i]));uv.Add(V2(uu[i]));indices.Add(i);
                if(i%3==2)Need(Vector3.Cross(vertices[i-1]-vertices[i-2],vertices[i]-vertices[i-2]).y>0,"PLAN_FILL_UP");
            }
            var seam=plan["seam"];var pp=(JArray)seam["positions"];var pairs=(JArray)seam["sourceEndpointPairs"];var tris=(JArray)seam["triangles"];
            Need(pairs.Count<=2000&&pp.Count==pairs.Count*4&&tris.Count==pairs.Count*6,"PLAN_SEAM_BUDGET");
            var allRows=((JArray)JObject.Parse(Read(Inputs))["targets"]).SelectMany(t=>(JArray)t["groundAllowlist"]).ToArray();
            var meshCache=new Dictionary<string,SourceMesh>(StringComparer.Ordinal);meshCache[(string)target["support"]["path"]]=sourceArrays;
            for(int i=0;i<pairs.Count;i++)
            {
                var pair=pairs[i];var old=pair["oldVisual"];var sr=pair["support"];
                Need((string)sr["target"]==(string)target["id"]&&(string)sr["mesh"]==(string)target["support"]["path"],"PLAN_SEAM_SUPPORT_IDENTITY");
                string path=(string)old["mesh"];Need(allRows.Any(r=>(string)r["path"]==path&&(long)r["goFileId"]==(long)old["goFileId"]),"PLAN_SEAM_OLD_VISUAL_ALLOWLIST");
                if(!meshCache.TryGetValue(path,out var oldMesh)){var loaded=AssetDatabase.LoadAssetAtPath<Mesh>(path);Need(loaded!=null&&loaded.isReadable,"PLAN_SEAM_OLD_MESH");oldMesh=new SourceMesh(loaded);meshCache.Add(path,oldMesh);}
                var p=new[]{V3(pp[i*4]),V3(pp[i*4+1]),V3(pp[i*4+2]),V3(pp[i*4+3])};
                for(int end=0;end<2;end++)
                {
                    var sp=Lift(sourceArrays,(int)sr["triangle"],Weights(pair["supportBarycentric"][end],0));
                    var vp=Lift(oldMesh,(int)old["triangle"],Weights(pair["oldVisualBarycentric"][end],0));
                    Need(Vector3.Distance(p[end],sp)<.00002f&&Vector3.Distance(p[3-end],vp)<.00002f&&Vector2.Distance(XZ(p[end]),XZ(p[3-end]))<.000001f,"PLAN_SEAM_MEASURED_ENDPOINT");
                }
                float measured=Mathf.Max(Mathf.Abs(p[0].y-p[3].y),Mathf.Abs(p[1].y-p[2].y));
                Need(Mathf.Abs(measured-(float)pair["maxMeasuredGap"])<.00002f,"PLAN_SEAM_MEASURED_GAP");
                float length=Vector2.Distance(XZ(p[0]),XZ(p[1]));var uv4=new[]{Vector2.zero,new Vector2(length*.5f,0),new Vector2(length*.5f,(p[2].y-p[1].y)*.5f),new Vector2(0,(p[3].y-p[0].y)*.5f)};
                int[] local={0,1,2,0,2,3};
                for(int k=0;k<6;k++)Need((int)tris[i*6+k]==i*4+local[k],"PLAN_SEAM_WINDING_SEQUENCE");
                for(int k=0;k<6;k+=3)
                {
                    var cross=Vector3.Cross(p[local[k+1]]-p[local[k]],p[local[k+2]]-p[local[k]]);
                    // A triangular wedge has one collapsed quad half at a height equality.
                    // Omit exactly zero-area float triangles only; do not lower or offset geometry.
                    if(cross.sqrMagnitude==0)continue;var normal=cross/Mathf.Sqrt(cross.sqrMagnitude);
                    for(int v=0;v<3;v++){indices.Add(vertices.Count);vertices.Add(p[local[k+v]]);normals.Add(normal);uv.Add(uv4[local[k+v]]);}
                }
            }
            Need(vertices.Count<65535,"PLAN_16BIT_VERTEX_BUDGET");
            var mesh=new Mesh{name="Ground78 clipped fill and measured seam / "+(string)target["id"]};
            mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetUVs(0,uv);mesh.SetTriangles(indices,0);mesh.RecalculateBounds();mesh.RecalculateTangents();return mesh;
        }
        static void ValidateMesh(JToken target,Mesh actual)
        {
            Need(actual!=null&&actual.isReadable&&actual.subMeshCount==1,"DERIVED_MESH_READABLE");var expected=BuildMesh(target);
            try
            {
                Need(actual.vertices.SequenceEqual(expected.vertices)&&actual.normals.SequenceEqual(expected.normals)&&actual.uv.SequenceEqual(expected.uv)&&actual.triangles.SequenceEqual(expected.triangles)&&actual.tangents.SequenceEqual(expected.tangents)&&actual.bounds.Equals(expected.bounds),"DERIVED_MESH_EXACT_ARRAYS");
            }
            finally { UnityEngine.Object.DestroyImmediate(expected); }
        }

        static string Hierarchy(Transform t) => t.parent==null?t.name:Hierarchy(t.parent)+"/"+t.name;
        static JObject MeasureTarget(JToken target, PhysicsScene physics)
        {
            string supportPath=(string)target["support"]["path"];var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(supportPath);Need(mesh!=null&&mesh.uv.Length==mesh.vertexCount&&mesh.normals.Length==mesh.vertexCount,"SUPPORT_NORMAL_UV");
            var bounds=mesh.bounds;var vv=mesh.vertices;var ii=mesh.triangles;for(int n=0;n<ii.Length;n+=3)Need(Vector3.Cross(vv[ii[n+1]]-vv[ii[n]],vv[ii[n+2]]-vv[ii[n]]).y>0,"SUPPORT_UP_WINDING");
            var expected=(JArray)target["supportBounds"];for(int axis=0;axis<3;axis++)Need(Mathf.Abs(bounds.min[axis]-(float)expected[0][axis])<.00001f&&Mathf.Abs(bounds.max[axis]-(float)expected[1][axis])<.00001f,"ACTUAL_MESH_BOUNDS");var exactSupport=Triangles(mesh,Matrix4x4.identity,true,bounds);
            var proposal=BuildMesh(target); List<Triangle> support;
            try { support=Triangles(proposal,Matrix4x4.identity,true,bounds); }
            finally { UnityEngine.Object.DestroyImmediate(proposal); }
            var collision=EditorSceneManager.OpenScene((string)target["collision"]["path"],OpenSceneMode.Additive);
            try{var matches=collision.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<MeshCollider>(true)).Where(c=>c.sharedMesh==mesh).ToArray();Need(matches.Length==1&&matches[0].enabled&&!matches[0].isTrigger&&matches[0].gameObject.activeInHierarchy&&Identity(matches[0].transform.localToWorldMatrix),"EXACT_SUPPORT_COLLIDER");Need(Hierarchy(matches[0].transform).EndsWith(GroundHierarchy,StringComparison.Ordinal),"EXACT_SUPPORT_SOURCE_HIERARCHY");}
            finally{Need(EditorSceneManager.CloseScene(collision,true),"COLLISION_CLOSE");}
            var scene=EditorSceneManager.OpenScene((string)target["visual"]["path"],OpenSceneMode.Additive);var all=new List<Triangle>();var ground=new List<Triangle>();var selected=new JArray();
            try
            {
                var filters=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<MeshFilter>(true)).ToArray();
                foreach(var row in (JArray)target["groundAllowlist"])
                {
                    var ms=AssetDatabase.LoadAssetAtPath<Mesh>((string)row["path"]);long id=(long)row["goFileId"];var f=filters.Single(x=>GlobalObjectId.GetGlobalObjectIdSlow(x.gameObject).targetObjectId==(ulong)id);var renderer=f.GetComponent<MeshRenderer>();
                    Need(f.sharedMesh==ms&&f.gameObject.name==(string)row["sceneObjectName"]&&renderer!=null&&renderer.enabled&&f.gameObject.activeInHierarchy&&Identity(f.transform.localToWorldMatrix),"EXACT_GROUND_ALLOWLIST_OBJECT");
                    selected.Add((string)row["guid"]);ground.AddRange(Triangles(ms,Matrix4x4.identity,true,new Bounds(new Vector3(0,0,180),new Vector3(100,2048,560)),(ulong)id));
                }
                var groundGuids=new HashSet<string>(((JArray)target["groundAllowlist"]).Select(x=>(string)x["guid"]),StringComparer.Ordinal);
                foreach(var f in filters){var rr=f.GetComponent<MeshRenderer>();if(rr==null||!rr.enabled||!f.gameObject.activeInHierarchy||f.sharedMesh==null)continue;var rb=rr.bounds;bool isGround=groundGuids.Contains(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(f.sharedMesh)));if(rb.max.x<bounds.min.x||rb.min.x>bounds.max.x||rb.max.z<bounds.min.z||rb.min.z>bounds.max.z||!isGround&&(rb.min.y>bounds.max.y+NearPlaneEpsilon||rb.max.y<bounds.min.y-NearPlaneEpsilon))continue;all.AddRange(Triangles(f.sharedMesh,f.transform.localToWorldMatrix,isGround,bounds,GlobalObjectId.GetGlobalObjectIdSlow(f.gameObject).targetObjectId,f.gameObject.name));}
                var probes=new JArray();var holes=new[]{new Vector2(41.045536f,-13.1289091f),new Vector2(44.2742695f,-9.3111506f),new Vector2(47.503003f,-5.4933921f),new Vector2(40.5f,-12.5f)};
                var points=new List<(string,Vector2)>();if((string)target["id"]=="surface-16-15"){for(int i=0;i<holes.Length;i++)points.Add(("old-hole-"+i,holes[i]));foreach(float x in new[]{-.25f,.25f})foreach(float z in new[]{-.25f,.25f})points.Add(("hole-width-corner",holes[0]+new Vector2(x,z)));points.Add(("terrain-return",new Vector2(50.7317365f,-1.6756336f)));}
                string tile=(string)target["id"];points.Add(("quarter",new Vector2(tile=="surface-15-15"||tile=="surface-15-16"?-24:24,tile.EndsWith("-15",StringComparison.Ordinal)?-37:11)));
                if(tile.EndsWith("-16",StringComparison.Ordinal))foreach(float z in new[]{50f,200f,400f})points.Add(("road-unchanged",new Vector2(tile=="surface-15-16"?-2:2,z)));
                foreach(var p in points){var g=Height(ground,p.Item2);float? after=Height(support,p.Item2);var origin=new Vector3(p.Item2.x,8,p.Item2.y);Need(physics.Raycast(origin,Vector3.down,out var hit,16,UnityEngine.Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),"REAL_SUPPORT_RAY:"+p.Item1);if(p.Item1.StartsWith("old-hole",StringComparison.Ordinal)||p.Item1=="hole-width-corner")Need(!g.HasValue&&after.HasValue,"POSITIVE_WIDTH_SOURCE_HOLE");if(p.Item1=="road-unchanged")Need(g.HasValue&&!after.HasValue&&Mathf.Abs(g.Value-hit.point.y)<.001f,"ROAD_ALREADY_COVERED_NOT_REPAIRED");probes.Add(new JObject{["kind"]=p.Item1,["xz"]=new JArray(p.Item2.x,p.Item2.y),["oldGroundVisualY"]=g.HasValue?new JValue(g.Value):JValue.CreateNull(),["plannedExactSupportY"]=after.HasValue?new JValue(after.Value):JValue.CreateNull(),["physicsSupportY"]=hit.point.y});}
                return new JObject{["id"]=target["id"],["supportPath"]=supportPath,["supportSha256"]=Hash(supportPath),["identityWorldMatrix"]=true,["boundsCenter"]=Vec(bounds.center),["boundsExtents"]=Vec(bounds.extents),["vertices"]=mesh.vertexCount,["triangles"]=mesh.triangles.Length/3,["UV0Count"]=mesh.uv.Length,["plannedFillTriangles"]=support.Count,["clippedPlanSha256"]=PlanSha,["seamRequiresActualVisualInspection"]=true,["selectedGroundGuids"]=selected,["overlap"]=ReviewContacts(target,OverlapCensus(support,all)),["probeVisualScope"]="only exact allowlisted ground; roofs/props are excluded; terrain-return checks physical support outside restored mesh",["probes"]=probes};
            }
            finally{Need(EditorSceneManager.CloseScene(scene,true),"VISUAL_CLOSE");}
        }
        public static void RunPreflight()
        {
            EditorGuard();Need(!Directory.Exists(Disk(Execution))&&!Directory.Exists(Disk(Repair)),"PREFLIGHT_CREATE_ONLY");var input=LoadInputs(true);S4WorldPolishRepair77.ValidateForBuild(BaseRuntime);
            Create(Preimage,Read(ScenePath));var rows=new JArray();JArray sources=null;Exception failure=null;
            try
            {
                // Existing saved own scratch first; no author scene is opened or saved.
                EditorSceneManager.OpenScene(S4WorldPolishRepair77.Repair+"/MeasurementScratch.unity",OpenSceneMode.Single);
                var type=typeof(S4WorldPolishRepair77).GetNestedType("MeasurementWorld",BindingFlags.NonPublic);Need(type!=null,"PINNED_MEASUREMENT_WORLD");
                using(var world=(IDisposable)Activator.CreateInstance(type,new object[]{JObject.Parse(Read(BaseRuntime)),JObject.Parse(Read(BaseFull)),Vector3.zero}))
                {
                    var physics=(PhysicsScene)type.GetProperty("Physics",BindingFlags.Public|BindingFlags.Instance).GetValue(world);Need(physics.IsValid()&&physics!=UnityEngine.Physics.defaultPhysicsScene,"ISOLATED_PHYSICS");sources=(JArray)((JArray)type.GetField("Sources",BindingFlags.Public|BindingFlags.Instance).GetValue(world)).DeepClone();Need(sources.Count==9,"PINNED_NINE_COLLISION_TILES");
                    foreach(var target in (JArray)input["targets"])rows.Add(MeasureTarget(target,physics));
                }
                LoadInputs(true);Need(Hash(Preimage)==SceneSha,"UNCHANGED_MAIN_PREIMAGE");
            }
            catch(Exception e){failure=e;}
            Json(Census,new JObject{["schema"]="devgame-s4-garage-ground-clip-preflight078-v1",["status"]=failure==null?"MEASURED_EDITOR_NOT_GAME_PASS":"INCOMPLETE_NOT_GAME_PASS",["errorType"]=failure?.GetType().Name,["errorCode"]=SafeCode(failure),["helperSha256"]=Hash(Helper),["inputsSha256"]=InputsSha,["planSha256"]=PlanSha,["sceneBeforeSha256"]=SceneSha,["sceneCurrentSha256"]=Hash(ScenePath),["authorSaved"]=false,["DBAccessed"]=false,["collisionSources"]=sources,["targetCount"]=rows.Count,["targets"]=rows,["requiresReview"]=failure!=null||rows.Count!=4||rows.Any(t=>(bool)t["overlap"]["requiresReview"])});
            if(failure!=null)throw new InvalidDataException("S4_GROUND78_PREFLIGHT_INCOMPLETE",failure);Debug.Log("S4_GROUND78_PREFLIGHT_MEASURED_REVIEW_REQUIRED:"+rows.Any(t=>(bool)t["overlap"]["requiresReview"]));
        }
        static string MainText(string before,string guid,string hash)
        {
            var blocks=Regex.Matches(before,@"(?ms)^--- !u!\d+ &\d+\r?\n.*?(?=^--- !u!|\z)").Cast<Match>().Where(m=>m.Value.Contains("m_EditorClassIdentifier: DevGame.S1::DevGame.S1.S4WorldBootstrap")).ToArray();Need(blocks.Length==1,"BOOTSTRAP_OWNER");string b=blocks[0].Value;
            foreach(var pair in new[]{("OriginalManifest","{fileID: 4900000, guid: "+guid+", type: 3}"),("ExpectedManifestSha256",hash)}){var rx=new Regex(@"(?m)^  "+pair.Item1+@": [^\r\n]+");Need(rx.Matches(b).Count==1,"BOOTSTRAP_FIELD");b=rx.Replace(b,"  "+pair.Item1+": "+pair.Item2,1);}return before.Substring(0,blocks[0].Index)+b+before.Substring(blocks[0].Index+blocks[0].Length);
        }
        static string VisualText(JToken target,int n)
        {
            string before=Read((string)target["visual"]["path"]),guid=AssetDatabase.AssetPathToGUID(NewMesh(target)); Need(Regex.IsMatch(guid,"^[0-9a-f]{32}$"),"DERIVED_MESH_GUID");long id=7800000001L+n*10;for(long i=id;i<id+4;i++)Need(!Regex.IsMatch(before,@"(?m)^--- !u!\d+ &"+i+@"(?:\s|$)"),"NEW_OBJECT_ID_COLLISION");
            string mat=(string)JObject.Parse(Read(Inputs))["material"]["guid"];var renderers=Regex.Matches(before,@"(?ms)^--- !u!23 &\d+\r?\n.*?(?=^--- !u!|\z)").Cast<Match>().Where(m=>m.Value.Contains("guid: "+mat)).ToArray();Need(renderers.Length>0,"PINNED_TERRAIN_RENDERER_TEMPLATE");string renderer=renderers[0].Value;
            renderer=Regex.Replace(renderer,@"^--- !u!23 &\d+","--- !u!23 &"+(id+3));renderer=Regex.Replace(renderer,@"(?m)^  m_GameObject: \{fileID: \d+\}","  m_GameObject: {fileID: "+id+"}");renderer=Regex.Replace(renderer,@"(?ms)(^  m_Materials:\r?\n).*?(?=^  m_StaticBatchInfo:)","$1  - {fileID: 2100000, guid: "+mat+", type: 2}\n");
            string objects=$"--- !u!1 &{id}\nGameObject:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {{fileID: 0}}\n  m_PrefabInstance: {{fileID: 0}}\n  m_PrefabAsset: {{fileID: 0}}\n  serializedVersion: 6\n  m_Component:\n  - component: {{fileID: {id+1}}}\n  - component: {{fileID: {id+2}}}\n  - component: {{fileID: {id+3}}}\n  m_Layer: 0\n  m_Name: Restored clipped Zastava Ground / {target["id"]}\n  m_TagString: Untagged\n  m_Icon: {{fileID: 0}}\n  m_NavMeshLayer: 0\n  m_StaticEditorFlags: 0\n  m_IsActive: 1\n--- !u!4 &{id+1}\nTransform:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {{fileID: 0}}\n  m_PrefabInstance: {{fileID: 0}}\n  m_PrefabAsset: {{fileID: 0}}\n  m_GameObject: {{fileID: {id}}}\n  serializedVersion: 2\n  m_LocalRotation: {{x: 0, y: 0, z: 0, w: 1}}\n  m_LocalPosition: {{x: 0, y: 0, z: 0}}\n  m_LocalScale: {{x: 1, y: 1, z: 1}}\n  m_ConstrainProportionsScale: 0\n  m_Children: []\n  m_Father: {{fileID: 0}}\n  m_LocalEulerAnglesHint: {{x: 0, y: 0, z: 0}}\n--- !u!33 &{id+2}\nMeshFilter:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {{fileID: 0}}\n  m_PrefabInstance: {{fileID: 0}}\n  m_PrefabAsset: {{fileID: 0}}\n  m_GameObject: {{fileID: {id}}}\n  m_Mesh: {{fileID: 4300000, guid: {guid}, type: 2}}\n"+renderer;
            var roots=new Regex(@"(?ms)^--- !u!1660057539 &\d+\r?\nSceneRoots:\r?\n.*?\z");var rr=roots.Matches(before);Need(rr.Count==1&&rr[0].Value.Contains("  m_Roots:\n"),"SCENE_ROOTS_FORMAT");return before.Substring(0,rr[0].Index)+objects+rr[0].Value+"  - {fileID: "+(id+1)+"}\n";
        }
        static JObject Derive(JObject baseline,JArray rows,bool full)
        {
            var doc=(JObject)baseline.DeepClone();int tiles=0,builds=0;foreach(var row in rows){string old=(string)row["oldPath"],next=(string)row["newPath"];foreach(JObject t in (JArray)doc["Surface"]["Tiles"])if((string)t["VisualScene"]==old){t["VisualScene"]=next;tiles++;}var b=(JArray)doc["BuildScenes"];for(int i=0;i<b.Count;i++)if((string)b[i]==old){b[i]=next;builds++;}if(full) {
                    foreach(bool meta in new[]{false,true})((JArray)doc["SourcePins"]).Add(new JObject{["Path"]=next+(meta?".meta":""),["Sha256"]=row[meta?"newMetaSha256":"newSha256"],["Guid"]=meta?"":(string)row["newGuid"],["Role"]=meta?"garage-ground78-derived-visual-meta":"garage-ground78-derived-visual"});
                    foreach(bool meta in new[]{false,true})((JArray)doc["SourcePins"]).Add(new JObject{["Path"]=(string)row["meshPath"]+(meta?".meta":""),["Sha256"]=row[meta?"meshMetaSha256":"meshSha256"],["Guid"]=meta?"":(string)row["meshGuid"],["Role"]=meta?"garage-ground78-derived-mesh-meta":"garage-ground78-derived-mesh"});
                }}
            Need(tiles==4&&builds==4&&((JArray)doc["BuildScenes"]).Count==2049,"EXACT_FOUR_VISUAL_REMAPS");doc["GarageGroundRepair"]=new JObject{["schema"]="devgame-s4-garage-ground078-r2-v1",["baseRuntime"]=BaseRuntime,["baseRuntimeSha256"]=RuntimeSha,["baseFull"]=BaseFull,["baseFullSha256"]=FullSha,["receipt"]=Receipt};return doc;
        }
        public static void Apply()
        {
            EditorGuard();var input=LoadInputs(true);Need(!Directory.Exists(Disk(Repair))&&!File.Exists(Disk(Repair+".meta")),"REPAIR_CREATE_ONLY");var measured=JObject.Parse(Read(Census));Need((string)measured["status"]=="MEASURED_EDITOR_NOT_GAME_PASS"&&!(bool)measured["requiresReview"]&&(int)measured["targetCount"]==4&&(string)measured["helperSha256"]==Hash(Helper)&&(string)measured["inputsSha256"]==InputsSha&&(string)measured["planSha256"]==PlanSha&&Hash(Preimage)==SceneSha,"PREFLIGHT_CLEAR_REQUIRED");
            // No edit-mode SaveScene; main is closed before its two serialized fields are replaced.
            EditorSceneManager.OpenScene(S4WorldPolishRepair77.Repair+"/MeasurementScratch.unity",OpenSceneMode.Single);var rows=new JArray();Directory.CreateDirectory(Disk(Repair));
            try
            {
                int n=0;foreach(var target in (JArray)input["targets"]){
                    string mp=NewMesh(target);Directory.CreateDirectory(Path.GetDirectoryName(Disk(mp)));
                    AssetDatabase.ImportAsset(Repair,ImportAssetOptions.ForceSynchronousImport);AssetDatabase.ImportAsset(Repair+"/Meshes",ImportAssetOptions.ForceSynchronousImport);
                    Need(!File.Exists(Disk(mp))&&!File.Exists(Disk(mp+".meta")),"MESH_CREATE_ONLY");
                    var generated=BuildMesh(target); AssetDatabase.CreateAsset(generated,mp); AssetDatabase.SaveAssetIfDirty(generated);AssetDatabase.ImportAsset(mp,ImportAssetOptions.ForceSynchronousImport);
                    ValidateMesh(target,AssetDatabase.LoadAssetAtPath<Mesh>(mp));
                    string path=NewVisual(target);Create(path,VisualText(target,n++));AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);string guid=AssetDatabase.AssetPathToGUID(path);Need(Regex.IsMatch(guid,"^[0-9a-f]{32}$")&&guid!=(string)target["visual"]["guid"],"NEW_VISUAL_GUID");rows.Add(new JObject{["id"]=target["id"],["oldPath"]=target["visual"]["path"],["newPath"]=path,["newSha256"]=Hash(path),["newMetaSha256"]=Hash(path+".meta"),["newGuid"]=guid,["addedRenderers"]=1,["supportGuid"]=target["support"]["guid"],["meshPath"]=mp,["meshGuid"]=AssetDatabase.AssetPathToGUID(mp),["meshSha256"]=Hash(mp),["meshMetaSha256"]=Hash(mp+".meta"),["meshVertices"]=generated.vertexCount,["meshTriangles"]=generated.triangles.Length/3});}
                Json(Full,Derive(JObject.Parse(Read(BaseFull)),rows,true));var runtime=Derive(JObject.Parse(Read(BaseRuntime)),rows,false);runtime["EvidenceManifest"]=Full;runtime["EvidenceManifestSha256"]=Hash(Full);Json(Runtime,runtime);AssetDatabase.ImportAsset(Full,ImportAssetOptions.ForceSynchronousImport);AssetDatabase.ImportAsset(Runtime,ImportAssetOptions.ForceSynchronousImport);LoadInputs(true);
                string runtimeGuid=AssetDatabase.AssetPathToGUID(Runtime),after=MainText(Read(Preimage),runtimeGuid,Hash(Runtime));Need(Regex.IsMatch(runtimeGuid,"^[0-9a-f]{32}$"),"RUNTIME_GUID");string tmp=ScenePath+".ground78.tmp";Create(tmp,after);File.Replace(Disk(tmp),Disk(ScenePath),null);AssetDatabase.ImportAsset(ScenePath,ImportAssetOptions.ForceSynchronousImport);
                Json(Receipt,new JObject{["schema"]="devgame-s4-garage-ground078-r2-v1",["status"]="REPAIRED_EDITOR_NOT_GAME_PASS",["helperSha256"]=Hash(Helper),["inputsSha256"]=InputsSha,["planSha256"]=PlanSha,["preflightSha256"]=Hash(Census),["sceneBeforeSha256"]=SceneSha,["sceneAfterSha256"]=Hash(ScenePath),["runtimeSha256"]=Hash(Runtime),["fullSha256"]=Hash(Full),["runtimeGuid"]=runtimeGuid,["runtimeMetaSha256"]=Hash(Runtime+".meta"),["fullMetaSha256"]=Hash(Full+".meta"),["addedRenderers"]=4,["authorSaved"]=false,["DBAccessed"]=false,["allowedMainFields"]=new JArray("bootstrap.OriginalManifest","bootstrap.ExpectedManifestSha256"),["visuals"]=rows});ValidateForBuild(Runtime);Debug.Log("S4_GROUND78_REPAIRED_EDITOR_NOT_GAME_PASS");
            }
            catch(Exception e){if(!File.Exists(Disk(Repair+"/FAILED.json")))Json(Repair+"/FAILED.json",new JObject{["status"]="FAILED_OR_PARTIAL_NOT_GAME_PASS",["errorType"]=e.GetType().Name,["errorCode"]=SafeCode(e),["sceneCurrentSha256"]=Hash(ScenePath),["preimageSha256"]=Hash(Preimage),["rerun"]="refused; preserve outputs and inspect"});throw;}
        }
        // Returns the historically accepted polish receipt for the unchanged host→height→77 chain.
        public static JObject ValidateForBuild(string manifest)
        {
            Need(manifest==Runtime,"BUILD_EXACT_NEW_RUNTIME");var input=LoadInputs(false);var receipt=JObject.Parse(Read(Receipt));var census=JObject.Parse(Read(Census));var rows=(JArray)receipt["visuals"];
            Need((string)receipt["schema"]=="devgame-s4-garage-ground078-r2-v1"&&(string)receipt["status"]=="REPAIRED_EDITOR_NOT_GAME_PASS"&&!(bool)receipt["authorSaved"]&&!(bool)receipt["DBAccessed"]&&!File.Exists(Disk(Repair+"/FAILED.json")),"BUILD_RECEIPT");
            Need(Hash(Preimage)==SceneSha&&(string)receipt["sceneBeforeSha256"]==SceneSha&&Hash(Helper)==(string)receipt["helperSha256"]&&InputsSha==(string)receipt["inputsSha256"]&&PlanSha==(string)receipt["planSha256"]&&PlanSha==(string)census["planSha256"]&&Hash(Census)==(string)receipt["preflightSha256"]&&!(bool)census["requiresReview"]&&(string)census["helperSha256"]==Hash(Helper),"BUILD_PREFLIGHT_CHAIN");
            Need(rows.Count==4&&(int)receipt["addedRenderers"]==4,"BUILD_FOUR_NEW_RENDERERS");int n=0;foreach(var target in (JArray)input["targets"]){var row=rows[n];string path=NewVisual(target);Need((string)row["id"]==(string)target["id"]&&(string)row["oldPath"]==(string)target["visual"]["path"]&&(string)row["newPath"]==path&&(string)row["supportGuid"]==(string)target["support"]["guid"]&&(int)row["addedRenderers"]==1,"BUILD_EXACT_TARGET");Need(Hash(path)==(string)row["newSha256"]&&Hash(path+".meta")== (string)row["newMetaSha256"]&&AssetDatabase.AssetPathToGUID(path)==(string)row["newGuid"]&&(string)row["newGuid"]!=(string)target["visual"]["guid"]&&Read(path)==VisualText(target,n++),"BUILD_VISUAL_BYTE_WHITELIST");
                string mp=NewMesh(target);Need((string)row["meshPath"]==mp&&Hash(mp)==(string)row["meshSha256"]&&Hash(mp+".meta")== (string)row["meshMetaSha256"]&&AssetDatabase.AssetPathToGUID(mp)==(string)row["meshGuid"],"BUILD_DERIVED_MESH_PINS");
                var actual=AssetDatabase.LoadAssetAtPath<Mesh>(mp);ValidateMesh(target,actual);Need(actual.vertexCount==(int)row["meshVertices"]&&actual.triangles.Length/3==(int)row["meshTriangles"],"BUILD_DERIVED_MESH_COUNTS");}
            Need(Hash(Runtime)==(string)receipt["runtimeSha256"]&&Hash(Full)==(string)receipt["fullSha256"]&&Hash(Runtime+".meta")== (string)receipt["runtimeMetaSha256"]&&Hash(Full+".meta")== (string)receipt["fullMetaSha256"],"BUILD_NEW_MANIFEST_PINS");Need(JToken.DeepEquals(Derive(JObject.Parse(Read(BaseFull)),rows,true),JObject.Parse(Read(Full))),"BUILD_FULL_WHITELIST");var runtime=Derive(JObject.Parse(Read(BaseRuntime)),rows,false);runtime["EvidenceManifest"]=Full;runtime["EvidenceManifestSha256"]=Hash(Full);Need(JToken.DeepEquals(runtime,JObject.Parse(Read(Runtime))),"BUILD_RUNTIME_WHITELIST");
            Need(AssetDatabase.AssetPathToGUID(Runtime)==(string)receipt["runtimeGuid"]&&Read(ScenePath)==MainText(Read(Preimage),(string)receipt["runtimeGuid"],Hash(Runtime))&&Hash(ScenePath)==(string)receipt["sceneAfterSha256"],"BUILD_MAIN_EXACT_TWO_FIELDS");return JObject.Parse(Read(S4WorldPolishRepair77.Receipt));
        }
        public static string[] BuildEvidencePaths() => S4WorldPolishRepair77.BuildEvidencePaths().Concat(new[]{Helper,Helper+".meta",PreviousHelper,PreviousHelper+".meta",PreviousSourceArchive,ContactReview,ContactReview+".meta",ContactReference,Plan,Plan+".meta",Inputs,Inputs+".meta",Receipt,Runtime,Runtime+".meta",Full,Full+".meta","repo:"+Census,"repo:"+Preimage}).Concat(((JArray)JObject.Parse(Read(Inputs))["targets"]).SelectMany(t=>new[]{NewVisual(t),NewVisual(t)+".meta",NewMesh(t),NewMesh(t)+".meta"})).Distinct(StringComparer.Ordinal).ToArray();
    }
}
