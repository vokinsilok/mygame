using System;
using System.IO;
using System.Linq;
using DevGame.S1;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace DevGame.S4.Editor
{
    // Readonly диагностика ссылок persistent prefab после сохранения; не исправляет asset.
    public static class S4BallisticPrefabSurvey
    {
        public static void Capture()
        {
            const string path="Assets/DevGame/S4/Content/ActorsVehicles/v5/Prefabs/Vehicles/bicycle.prefab";
            var root=AssetDatabase.LoadAssetAtPath<GameObject>(path);var rig=root.GetComponent<S4VehicleBallisticRig>();var body=root.GetComponent<Rigidbody>();
            var shapes=rig.Parts.SelectMany(p=>p.QueryShapes).Concat(rig.Seats.SelectMany(s=>s.BodyShapes).Select(s=>s.Shape)).ToArray();
            var rows=new JArray();
            foreach(var c in shapes)
            {
                var b=S4VehicleBallisticRig.PrimitiveBounds(c);var m=c.transform.localToWorldMatrix;
                rows.Add(new JObject{{"name",c.name},{"enabled",c.enabled},{"activeSelf",c.gameObject.activeSelf},{"activeHierarchy",c.gameObject.activeInHierarchy},{"trigger",c.isTrigger},{"layer",c.gameObject.layer},
                    {"childOfRoot",c.transform.IsChildOf(root.transform)},{"bodyDefault",c.GetComponentInParent<Rigidbody>()==body},{"bodyIncludeInactive",c.GetComponentInParent<Rigidbody>(true)==body},
                    {"primitive",c.GetType().Name},{"centerFinite",Finite(b.center)},{"sizeFinitePositive",Finite(b.size)&&b.size.x>0&&b.size.y>0&&b.size.z>0},
                    {"matrixFinite",Finite(m.GetColumn(0))&&Finite(m.GetColumn(1))&&Finite(m.GetColumn(2))}});
            }
            string repo=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.."));string output=Path.Combine(repo,"work/s4-integration/ballistic-prefab-survey31.json");
            var result=new JObject{{"path",path},{"persistent",EditorUtility.IsPersistent(root)},{"rootActiveSelf",root.activeSelf},{"rootActiveHierarchy",root.activeInHierarchy},{"count",shapes.Length},{"unique",shapes.Distinct().Count()},{"shapes",rows}};
            using var f=new FileStream(output,FileMode.CreateNew,FileAccess.Write);using var w=new StreamWriter(f);w.Write(result.ToString(Newtonsoft.Json.Formatting.Indented));
        }
        static bool Finite(Vector3 p)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z);
        static bool Finite(Vector4 p)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z)&&float.IsFinite(p.w);
    }
}
