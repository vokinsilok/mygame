using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using UnityEngine;

namespace DevGame.S1.Editor
{
    // Editor-derived mesh: исходные UV/indices/material slots не меняются, нового skeleton нет.
    public static class S3BMeshSkinTransfer
    {
        [Serializable] public sealed class Cage
        {
            public Vector3 sourceCenter, sourceSize;
            public Vector3 sourceStart, sourceJoint, sourceEnd;
            public string targetStart, targetJoint, targetEnd;
            public bool sleeveBoundary; public float innerXAtZero,innerXSlope;
            public int side; // -1=left, +1=right; точное имя кости проверяется в существующем rig.
            public float edgeBlend = .04f, jointBlend = .05f, sourceRadius;
        }
        [Serializable] public sealed class Fit
        {
            public Vector3 position, euler, scale = Vector3.one;
            public string[] bodyMaterialPrefixes, allowedBonePrefixes;
            public Cage[] cages = Array.Empty<Cage>();
            public float maximumSurfaceDistance = .08f;
        }
        [Serializable] public sealed class Statistics
        {
            public int vertices, missed, rejectedLaterality, geodesicInfilled;
            public float maximumGeodesicReach;
            public string[] geodesicRegions;
            public float maximumDistance, p95Distance, minimumWeightSum = 1;
        }
        sealed class Triangle { public int a, b, c; public Vector3 A, B, C; public float badForLeft, badForRight; }
        const float Cell = .06f;
        static Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell), Mathf.FloorToInt(p.z / Cell));

        public static Mesh Bind(Mesh source, Matrix4x4 sourceToMetric, SkinnedMeshRenderer body, Transform output, Fit fit, out Statistics stats)
        {
            if (source == null || !source.isReadable || body == null || !body.sharedMesh.isReadable || fit.bodyMaterialPrefixes == null || fit.allowedBonePrefixes == null)
                throw new InvalidOperationException("S3B_READABLE_SOURCE_AND_EXPLICIT_ANATOMICAL_FILTERS_REQUIRED");
            var bodyMesh = body.sharedMesh; var weights = bodyMesh.boneWeights; var bones = body.bones;
            if (weights.Length != bodyMesh.vertexCount || bodyMesh.bindposes.Length != bones.Length || bones.Any(b => b == null)) throw new InvalidOperationException("S3B_BODY_SKIN_CONTRACT");
            var bodyVertices = bodyMesh.vertices.Select(body.transform.TransformPoint).ToArray();
            var grid = new Dictionary<Vector3Int, List<Triangle>>(); int triangleCount = 0;
            for (int slot = 0; slot < bodyMesh.subMeshCount; slot++)
            {
                string material = slot < body.sharedMaterials.Length && body.sharedMaterials[slot] != null ? body.sharedMaterials[slot].name : "";
                if (!fit.bodyMaterialPrefixes.Any(prefix => material.StartsWith(prefix, StringComparison.Ordinal))) continue;
                var indices = bodyMesh.GetTriangles(slot);
                for (int n = 0; n < indices.Length; n += 3)
                {
                    var t = new Triangle { a = indices[n], b = indices[n + 1], c = indices[n + 2] };
                    t.A = bodyVertices[t.a]; t.B = bodyVertices[t.b]; t.C = bodyVertices[t.c];
                    t.badForLeft=(Opposite(weights[t.a],bones,-1)+Opposite(weights[t.b],bones,-1)+Opposite(weights[t.c],bones,-1))/3; t.badForRight=(Opposite(weights[t.a],bones,1)+Opposite(weights[t.b],bones,1)+Opposite(weights[t.c],bones,1))/3;
                    if (Vector3.Cross(t.B - t.A, t.C - t.A).sqrMagnitude < 1e-14f) continue;
                    var min = Key(Vector3.Min(t.A, Vector3.Min(t.B, t.C))); var max = Key(Vector3.Max(t.A, Vector3.Max(t.B, t.C)));
                    for (int x = min.x; x <= max.x; x++) for (int y = min.y; y <= max.y; y++) for (int z = min.z; z <= max.z; z++)
                    { var k = new Vector3Int(x, y, z); if (!grid.TryGetValue(k, out var list)) grid.Add(k, list = new List<Triangle>()); list.Add(t); }
                    triangleCount++;
                }
            }
            if (triangleCount == 0) throw new InvalidOperationException("S3B_NO_MATCHING_BODY_SURFACE");
            var rigid = Matrix4x4.TRS(fit.position, Quaternion.Euler(fit.euler), fit.scale);
            var sourcePoints = source.vertices.Select(sourceToMetric.MultiplyPoint3x4).ToArray();
            var vertexSides=new int[sourcePoints.Length]; var targetPoints = new Vector3[sourcePoints.Length]; var targetWeights = new BoneWeight[sourcePoints.Length]; var distances = new float[sourcePoints.Length];
            stats = new Statistics { vertices = sourcePoints.Length }; int radius = Mathf.CeilToInt(fit.maximumSurfaceDistance / Cell);
            var visited = new HashSet<Triangle>(); var unbound=new StringBuilder("sx,sy,sz,tx,ty,tz,reason\n");
            for (int vertex = 0; vertex < sourcePoints.Length; vertex++)
            {
                var point = rigid.MultiplyPoint3x4(sourcePoints[vertex]); int side = 0; float strongest = 0;
                foreach (var cage in fit.cages)
                {
                    var sourceBounds = new Bounds(cage.sourceCenter, cage.sourceSize);
                    if (!sourceBounds.Contains(sourcePoints[vertex])) continue;
                    float tubeBlend=1; if(cage.sourceRadius>0){float distance=Mathf.Min(SegmentDistance(sourcePoints[vertex],cage.sourceStart,cage.sourceJoint),SegmentDistance(sourcePoints[vertex],cage.sourceJoint,cage.sourceEnd));if(distance>=cage.sourceRadius)continue;tubeBlend=Mathf.SmoothStep(0,1,(cage.sourceRadius-distance)/.015f);}
                    var edge = Vector3.Min(sourcePoints[vertex] - sourceBounds.min, sourceBounds.max - sourcePoints[vertex]);
                    float influence = Mathf.SmoothStep(0, 1, Mathf.Min(edge.x, edge.y, edge.z) / Mathf.Max(.0001f, cage.edgeBlend));
                    if(cage.sleeveBoundary)influence=Mathf.SmoothStep(0,1,(cage.side*sourcePoints[vertex].x-cage.innerXAtZero-cage.innerXSlope*sourcePoints[vertex].y)/Mathf.Max(.0001f,cage.edgeBlend));
                    influence *= tubeBlend; if (influence <= strongest) continue;
                    var s0 = rigid.MultiplyPoint3x4(cage.sourceStart); var s1 = rigid.MultiplyPoint3x4(cage.sourceJoint); var s2 = rigid.MultiplyPoint3x4(cage.sourceEnd);
                    var t0 = Bone(bones, cage.targetStart).position; var t1 = Bone(bones, cage.targetJoint).position; var t2 = Bone(bones, cage.targetEnd).position;
                    var q = rigid.MultiplyPoint3x4(sourcePoints[vertex]);
                    float along = Vector3.Dot(q - s0, (s2 - s0).normalized), joint = Vector3.Dot(s1 - s0, (s2 - s0).normalized);
                    float lower = Mathf.SmoothStep(0, 1, (along - joint + cage.jointBlend) / Mathf.Max(.0001f, 2 * cage.jointBlend));
                    var warped = Vector3.Lerp(Segment(q, s0, s1, t0, t1), Segment(q, s1, s2, t1, t2), lower);
                    point = Vector3.Lerp(rigid.MultiplyPoint3x4(sourcePoints[vertex]), warped, influence); side = cage.side; strongest = influence;
                }
                float best = fit.maximumSurfaceDistance * fit.maximumSurfaceDistance; Triangle nearest = null; Vector3 barycentric = default;
                vertexSides[vertex]=side; targetPoints[vertex]=output.InverseTransformPoint(point); var key = Key(point); visited.Clear();
                for (int x = -radius; x <= radius; x++) for (int y = -radius; y <= radius; y++) for (int z = -radius; z <= radius; z++)
                    if (grid.TryGetValue(key + new Vector3Int(x, y, z), out var candidates)) foreach (var tri in candidates)
                    {
                        if (!visited.Add(tri)) continue;
                        if (side != 0 && (side<0?tri.badForLeft:tri.badForRight) > .1f) { stats.rejectedLaterality++; continue; }
                        var bary = Closest(point, tri.A, tri.B, tri.C); var p = tri.A * bary.x + tri.B * bary.y + tri.C * bary.z;
                        float distance = (point - p).sqrMagnitude; if (distance >= best) continue;
                        best = distance; nearest = tri; barycentric = bary;
                    }
                if (nearest == null) { stats.missed++; unbound.AppendLine(sourcePoints[vertex].x+","+sourcePoints[vertex].y+","+sourcePoints[vertex].z+","+point.x+","+point.y+","+point.z+",distance"); continue; }
                var combined = new Dictionary<int, float>();
                Add(combined, weights[nearest.a], barycentric.x); Add(combined, weights[nearest.b], barycentric.y); Add(combined, weights[nearest.c], barycentric.z);
                var selected = combined.Where(pair => fit.allowedBonePrefixes.Any(prefix => bones[pair.Key].name.StartsWith(prefix, StringComparison.Ordinal)) && !IsOpposite(bones[pair.Key].name, side))
                    .OrderByDescending(pair => pair.Value).Take(4).ToArray();
                float sum = selected.Sum(pair => pair.Value); if (sum < .5f) { stats.missed++; unbound.AppendLine(sourcePoints[vertex].x+","+sourcePoints[vertex].y+","+sourcePoints[vertex].z+","+point.x+","+point.y+","+point.z+",weights"); continue; }
                stats.minimumWeightSum = Mathf.Min(stats.minimumWeightSum, sum); var b = new BoneWeight();
                for (int i = 0; i < selected.Length; i++) Set(ref b, i, selected[i].Key, selected[i].Value / sum);
                targetWeights[vertex] = b; targetPoints[vertex] = output.InverseTransformPoint(point); distances[vertex] = Mathf.Sqrt(best);
            }
            if(stats.missed>0)FillSeams(source,sourcePoints,targetPoints.Select(output.TransformPoint).ToArray(),vertexSides,targetWeights,stats);
            Array.Sort(distances); stats.maximumDistance = distances.LastOrDefault(); stats.p95Distance = distances.Length == 0 ? 0 : distances[Mathf.Min(distances.Length - 1, Mathf.FloorToInt(distances.Length * .95f))];
            if (stats.missed != 0) { Directory.CreateDirectory("MeshyPreviewEvidence/S3B");File.WriteAllText("MeshyPreviewEvidence/S3B/"+output.name+"-UNBOUND.csv",unbound.ToString());throw new InvalidOperationException("S3B_UNBOUND_VERTICES " + JsonUtility.ToJson(stats)); }
            var mesh = UnityEngine.Object.Instantiate(source); mesh.name = output.name + "_DerivedSkin"; mesh.vertices = targetPoints; mesh.boneWeights = targetWeights;
            mesh.bindposes = bones.Select(bone => bone.worldToLocalMatrix * output.localToWorldMatrix).ToArray();
            mesh.RecalculateBounds(); mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.UploadMeshData(false);
            return mesh;
        }
        static void FillSeams(Mesh source,Vector3[] sourcePoints,Vector3[] fitted,int[] sides,BoneWeight[] weights,Statistics stats)
        {
            if(stats.missed>Mathf.Max(8,source.vertexCount*.02f))return;const float limit=.04f;var graph=new List<int>[sourcePoints.Length];for(int i=0;i<graph.Length;i++)graph[i]=new List<int>();
            var indices=source.triangles;for(int i=0;i<indices.Length;i+=3)for(int e=0;e<3;e++){int a=indices[i+e],b=indices[i+(e+1)%3];graph[a].Add(b);graph[b].Add(a);}
            var seams=new Dictionary<Vector3Int,int>();for(int i=0;i<sourcePoints.Length;i++){var p=sourcePoints[i];var key=new Vector3Int(Mathf.RoundToInt(p.x*1000000),Mathf.RoundToInt(p.y*1000000),Mathf.RoundToInt(p.z*1000000));if(seams.TryGetValue(key,out int other)){graph[i].Add(other);graph[other].Add(i);}else seams.Add(key,i);}
            var original=weights.Select(w=>w.weight0>0).ToArray();var regions=new List<string>();
            for(int vertex=0;vertex<weights.Length;vertex++)if(!original[vertex])
            {
                var frontier=new List<KeyValuePair<int,float>>{new KeyValuePair<int,float>(vertex,0)};var visited=new HashSet<int>();var donors=new List<KeyValuePair<int,float>>();var donorPoints=new HashSet<Vector3>();
                while(frontier.Count>0&&donors.Count<4){int slot=0;for(int i=1;i<frontier.Count;i++)if(frontier[i].Value<frontier[slot].Value)slot=i;var current=frontier[slot];frontier.RemoveAt(slot);if(!visited.Add(current.Key))continue;
                    if(original[current.Key]&&sides[current.Key]==sides[vertex]&&donorPoints.Add(fitted[current.Key]))donors.Add(current);
                    foreach(int next in graph[current.Key]){float reach=current.Value+Vector3.Distance(fitted[current.Key],fitted[next]);if(reach<=limit&&!visited.Contains(next))frontier.Add(new KeyValuePair<int,float>(next,reach));}}
                if(donors.Count<2)continue;var combined=new Dictionary<int,float>();foreach(var donor in donors)Add(combined,weights[donor.Key],1/(.002f+donor.Value));var selected=combined.OrderByDescending(p=>p.Value).Take(4).ToArray();float sum=selected.Sum(p=>p.Value);var result=new BoneWeight();for(int i=0;i<selected.Length;i++)Set(ref result,i,selected[i].Key,selected[i].Value/sum);weights[vertex]=result;stats.missed--;stats.geodesicInfilled++;stats.maximumGeodesicReach=Mathf.Max(stats.maximumGeodesicReach,donors.Max(p=>p.Value));regions.Add(sides[vertex]<0?"left garment seam":sides[vertex]>0?"right garment seam":"central garment seam");
            }
            stats.geodesicRegions=regions.Distinct().ToArray();
        }
        static float SegmentDistance(Vector3 p,Vector3 a,Vector3 b){var d=b-a;return Vector3.Distance(p,a+d*Mathf.Clamp01(Vector3.Dot(p-a,d)/d.sqrMagnitude));}
        static Transform Bone(Transform[] bones, string name) => bones.SingleOrDefault(b => b.name == name) ?? throw new InvalidOperationException("S3B_BIND_BONE " + name);
        static Vector3 Segment(Vector3 p, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        { if ((b-a).sqrMagnitude < 1e-8f || (d-c).sqrMagnitude < 1e-8f) throw new InvalidOperationException("S3B_CALIBRATE_CAGE_ANCHORS"); return c + Quaternion.FromToRotation(b-a,d-c) * (p-a) * ((d-c).magnitude/(b-a).magnitude); }
        static bool IsOpposite(string name, int side) => side < 0 ? name.StartsWith("jnt_r_", StringComparison.Ordinal) : side > 0 && name.StartsWith("jnt_l_", StringComparison.Ordinal);
        static float Opposite(BoneWeight b, Transform[] bones, int side) => (IsOpposite(bones[b.boneIndex0].name,side)?b.weight0:0)+(IsOpposite(bones[b.boneIndex1].name,side)?b.weight1:0)+(IsOpposite(bones[b.boneIndex2].name,side)?b.weight2:0)+(IsOpposite(bones[b.boneIndex3].name,side)?b.weight3:0);
        static void Add(Dictionary<int,float> d, BoneWeight b, float factor) { Add(d,b.boneIndex0,b.weight0*factor);Add(d,b.boneIndex1,b.weight1*factor);Add(d,b.boneIndex2,b.weight2*factor);Add(d,b.boneIndex3,b.weight3*factor); }
        static void Add(Dictionary<int,float> d,int bone,float w) { if(w<=0)return;d[bone]=d.TryGetValue(bone,out float previous)?previous+w:w; }
        static void Set(ref BoneWeight b,int slot,int bone,float weight) { if(slot==0){b.boneIndex0=bone;b.weight0=weight;}else if(slot==1){b.boneIndex1=bone;b.weight1=weight;}else if(slot==2){b.boneIndex2=bone;b.weight2=weight;}else{b.boneIndex3=bone;b.weight3=weight;} }
        // Ближайшая точка на поверхности с barycentric weights, включая рёбра/вершины.
        static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            var ab=b-a;var ac=c-a;var ap=p-a;float d1=Vector3.Dot(ab,ap),d2=Vector3.Dot(ac,ap);if(d1<=0&&d2<=0)return new Vector3(1,0,0);
            var bp=p-b;float d3=Vector3.Dot(ab,bp),d4=Vector3.Dot(ac,bp);if(d3>=0&&d4<=d3)return new Vector3(0,1,0);
            float vc=d1*d4-d3*d2;if(vc<=0&&d1>=0&&d3<=0){float v=d1/(d1-d3);return new Vector3(1-v,v,0);}
            var cp=p-c;float d5=Vector3.Dot(ab,cp),d6=Vector3.Dot(ac,cp);if(d6>=0&&d5<=d6)return new Vector3(0,0,1);
            float vb=d5*d2-d1*d6;if(vb<=0&&d2>=0&&d6<=0){float w=d2/(d2-d6);return new Vector3(1-w,0,w);}
            float va=d3*d6-d5*d4;if(va<=0&&d4-d3>=0&&d5-d6>=0){float w=(d4-d3)/((d4-d3)+(d5-d6));return new Vector3(0,1-w,w);}
            float inverse=1/(va+vb+vc);float y=vb*inverse,z=vc*inverse;return new Vector3(1-y-z,y,z);
        }
    }
}
