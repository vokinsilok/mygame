using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
namespace DevGame.S4.Editor
{
    public static class S4WorkshopWallRepair93
    {
        const string Work="work/s5-completion/workshop-walls91/";
        static string Repo=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));
        static string Hash(string path){using var h=SHA256.Create();using var f=File.OpenRead(path);return string.Concat(h.ComputeHash(f).Select(b=>b.ToString("x2")));}
        static void Need(bool condition,string code){if(!condition)throw new InvalidOperationException("S5_WORKSHOP93_"+code);}
        public static void ValidateForBuild()
        {
            Need(Hash(Path.Combine(Repo,Work+"RUNTIME-BINDINGS93.json"))=="9e098290749c0f428fb78011f1092081f67babe6711acd4207d6271918a24dc6","BINDINGS_PIN");
            Need(Hash(Path.Combine(Repo,Work+"COPLANAR93-VERIFIED.json"))=="8a050b279311588174ec64df11f729aa8094e8a98b6c94ce4a1f012fd90e1324","GEOMETRY_PROOF_PIN");
            Need(Hash(Path.Combine(Repo,Work+"preview-r8/RESULT.json"))=="012477020f12faa9e3fb35c570b3b97b4ff6b536e56e4b83c5fc3e775a7de437","EDITOR_RENDER_PIN");
            Need(Hash(Path.Combine(Repo,Work+"runtime-lifecycle93.json"))=="ba2ca3d7f2746f70c7f903c93749c8937d7ca0707532e1815fd18d5f850b19b3","ACTUAL_PLAY_PRE_BATCH_PROOF");
            var doc=JObject.Parse(File.ReadAllText(Path.Combine(Repo,Work+"RUNTIME-BINDINGS93.json")));var rows=(JArray)doc["bindings"];Need(rows.Count==10,"BINDING_COUNT");
            foreach(var row in rows)
            {
                string original=(string)row["source"],resource=(string)row["resource"];
                Need(Hash(original)==(string)row["sourceSha256"]&&Hash(resource)==(string)row["resourceSha256"],"MESH_BYTES");
                Need(AssetDatabase.AssetPathToGUID(resource)==(string)row["resourceGuid"]&&resource=="Assets/DevGame/S1/Resources/"+(string)row["resourceKey"]+".asset","RESOURCE_BINDING");
                var before=AssetDatabase.LoadAssetAtPath<Mesh>(original);var after=AssetDatabase.LoadAssetAtPath<Mesh>(resource);
                Need(before!=null&&after!=null&&before.name==(string)row["sourceMeshName"]&&before.vertexCount==(int)row["sourceVertices"]&&after.vertexCount==(int)row["resourceVertices"]&&before.subMeshCount==1&&before.GetIndexCount(0)==(uint)(int)row["sourceIndices"]&&after.subMeshCount==1&&after.GetIndexCount(0)==after.vertexCount,"IMPORTED_MESH");
            }
        }
        public static string[] BuildEvidencePaths()
        {
            var doc=JObject.Parse(File.ReadAllText(Path.Combine(Repo,Work+"RUNTIME-BINDINGS93.json")));
            return ((JArray)doc["bindings"]).SelectMany(x=>new[]{(string)x["source"],(string)x["resource"]}).Concat(new[]{"repo:"+Work+"RUNTIME-BINDINGS93.json","repo:"+Work+"COPLANAR93.json","repo:"+Work+"runtime-lifecycle93.json","repo:"+Work+"COPLANAR93-VERIFIED.json","repo:"+Work+"preview-r8/RESULT.json"}).Distinct().ToArray();
        }
    }
}
