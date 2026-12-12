using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevGame.S1.Editor
{
    public static class S3BSubsetCompactor
    {
        [Serializable] sealed class Report { public int subsetCount, beforeVertices, referencedVertices, retainedVertices, wholeModelRetainedVertices; public bool visibleAttributesAndBindposesUnchanged=true; }
        public static Mesh Compact(Mesh source)
        {
            var used=source.triangles.Distinct().OrderBy(i=>i).ToArray();var map=new int[source.vertexCount];for(int i=0;i<used.Length;i++)map[used[i]]=i;
            var mesh=new Mesh{name=source.name,indexFormat=used.Length>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            var positions=source.vertices;mesh.vertices=used.Select(i=>positions[i]).ToArray();
            var normals=source.normals;if(normals.Length==source.vertexCount)mesh.normals=used.Select(i=>normals[i]).ToArray();
            var tangents=source.tangents;if(tangents.Length==source.vertexCount)mesh.tangents=used.Select(i=>tangents[i]).ToArray();
            if(source.HasVertexAttribute(VertexAttribute.Color)){if(source.GetVertexAttributeFormat(VertexAttribute.Color)==VertexAttributeFormat.UNorm8){var colors=source.colors32;mesh.colors32=used.Select(i=>colors[i]).ToArray();}else{var colors=source.colors;mesh.colors=used.Select(i=>colors[i]).ToArray();}}
            for(int channel=0;channel<8;channel++)
            {
                var attribute=(VertexAttribute)((int)VertexAttribute.TexCoord0+channel);if(!source.HasVertexAttribute(attribute))continue;var values=new List<Vector4>();source.GetUVs(channel,values);int dimension=source.GetVertexAttributeDimension(attribute);
                if(dimension==2)mesh.SetUVs(channel,used.Select(i=>new Vector2(values[i].x,values[i].y)).ToList());else if(dimension==3)mesh.SetUVs(channel,used.Select(i=>new Vector3(values[i].x,values[i].y,values[i].z)).ToList());else mesh.SetUVs(channel,used.Select(i=>values[i]).ToList());
            }
            var weights=source.boneWeights;if(weights.Length==source.vertexCount)mesh.boneWeights=used.Select(i=>weights[i]).ToArray();mesh.bindposes=source.bindposes;mesh.subMeshCount=source.subMeshCount;
            for(int slot=0;slot<source.subMeshCount;slot++)mesh.SetTriangles(source.GetTriangles(slot).Select(i=>map[i]).ToArray(),slot,false);
            for(int shape=0;shape<source.blendShapeCount;shape++)for(int frame=0;frame<source.GetBlendShapeFrameCount(shape);frame++){var dv=new Vector3[source.vertexCount];var dn=new Vector3[source.vertexCount];var dt=new Vector3[source.vertexCount];source.GetBlendShapeFrameVertices(shape,frame,dv,dn,dt);mesh.AddBlendShapeFrame(source.GetBlendShapeName(shape),source.GetBlendShapeFrameWeight(shape,frame),used.Select(i=>dv[i]).ToArray(),used.Select(i=>dn[i]).ToArray(),used.Select(i=>dt[i]).ToArray());}
            mesh.RecalculateBounds();mesh.UploadMeshData(false);return mesh;
        }
        public static void Run()
        {
            if(Path.GetFullPath(Application.dataPath+"/..")!="/Users/vokinsilok/DevGame/work/meshy-integration/PreviewProject")throw new InvalidOperationException("S3B_ISOLATED_ONLY");
            var c=JsonUtility.FromJson<S3BPresentationBuilder.Config>(File.ReadAllText("MESHY_S3B_BUILD.json"));var model=PrefabUtility.LoadPrefabContents(c.bodyPrefab);var report=new Report();string[] names={"BodyBase","BaseTorso","BasePants","BaseBoots"};
            try
            {
                foreach(var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(s=>names.Contains(s.name)))
                {
                    var source=skin.sharedMesh;if(!AssetDatabase.GetAssetPath(source).StartsWith("Assets/DevGame/S3/Content/Meshy/S3B/Meshes/",StringComparison.Ordinal))throw new InvalidOperationException("S3B_OWNED_SUBSET_ONLY");
                    int referenced=source.triangles.Distinct().Count();report.subsetCount++;report.beforeVertices+=source.vertexCount;report.referencedVertices+=referenced;string before=VisibleHash(source);var bounds=skin.localBounds;
                    if(referenced!=source.vertexCount){var compact=Compact(source);if(VisibleHash(compact)!=before)throw new InvalidOperationException("S3B_COMPACT_VISIBLE_ATTRIBUTE_MISMATCH");EditorUtility.CopySerialized(compact,source);UnityEngine.Object.DestroyImmediate(compact);EditorUtility.SetDirty(source);}
                    skin.localBounds=bounds;report.retainedVertices+=source.vertexCount;
                }
                report.wholeModelRetainedVertices=model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Sum(s=>s.sharedMesh.vertexCount);PrefabUtility.SaveAsPrefabAsset(model,c.bodyPrefab);AssetDatabase.SaveAssets();
                File.WriteAllText("MeshyPreviewEvidence/S3B/SUBSET_VERTEX_RETENTION.json",JsonUtility.ToJson(report,true)+"\n");Debug.Log("S3B_SUBSETS_COMPACT before="+report.beforeVertices+" retained="+report.retainedVertices+" wholeModel="+report.wholeModelRetainedVertices);
            }finally{PrefabUtility.UnloadPrefabContents(model);}
        }
        static string VisibleHash(Mesh mesh)
        {
            using var bytes=new MemoryStream();using(var writer=new BinaryWriter(bytes,System.Text.Encoding.UTF8,true))
            {
                var vertices=mesh.vertices;var normals=mesh.normals;var tangents=mesh.tangents;var uv=mesh.uv;var weights=mesh.boneWeights;
                writer.Write(mesh.subMeshCount);foreach(var bind in mesh.bindposes)for(int i=0;i<16;i++)writer.Write(bind[i]);
                for(int slot=0;slot<mesh.subMeshCount;slot++){var indices=mesh.GetTriangles(slot);writer.Write(indices.Length);foreach(int i in indices){writer.Write(vertices[i].x);writer.Write(vertices[i].y);writer.Write(vertices[i].z);if(normals.Length!=0){writer.Write(normals[i].x);writer.Write(normals[i].y);writer.Write(normals[i].z);}if(tangents.Length!=0){writer.Write(tangents[i].x);writer.Write(tangents[i].y);writer.Write(tangents[i].z);writer.Write(tangents[i].w);}if(uv.Length!=0){writer.Write(uv[i].x);writer.Write(uv[i].y);}if(weights.Length!=0){var b=weights[i];writer.Write(b.boneIndex0);writer.Write(b.boneIndex1);writer.Write(b.boneIndex2);writer.Write(b.boneIndex3);writer.Write(b.weight0);writer.Write(b.weight1);writer.Write(b.weight2);writer.Write(b.weight3);}}}
            }
            using var sha=SHA256.Create();return Convert.ToBase64String(sha.ComputeHash(bytes.ToArray()));
        }
    }
}
