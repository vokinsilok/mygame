using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DevGame.S4.Editor
{
    public static class S4ImportedAxesSurvey
    {
        [Serializable] sealed class Point { public string name; public Vector3 position,forward,up,localScale,euler; }
        [Serializable] sealed class Model { public string id; public Vector3 rootScale,rootEuler; public Point[] points; }
        [Serializable] sealed class Report { public string state="readonly-import-inspection-not-game"; public Model[] models; }
        public static void Run()
        { Survey("imported-axes-survey.json"); }
        public static void ConfigureCarAndSurvey()
        {
            const string path="Assets/DevGame/S4/Content/ActorsVehicles/v2/Models/car.fbx";
            string before=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../../work/s4-integration/car-axis-probe-before.meta"));
            File.Copy(path+".meta",before,false);
            var importer=(ModelImporter)AssetImporter.GetAtPath(path);
            importer.globalScale=1;importer.useFileScale=true;importer.bakeAxisConversion=true;importer.preserveHierarchy=true;
            importer.isReadable=true;importer.optimizeGameObjects=false;importer.meshCompression=ModelImporterMeshCompression.Off;
            importer.importNormals=ModelImporterNormals.Import;importer.importTangents=ModelImporterTangents.CalculateMikk;
            importer.importAnimation=false;importer.animationType=ModelImporterAnimationType.None;importer.SaveAndReimport();
            Survey("imported-axes-survey18.json");
        }
        static void Survey(string filename)
        {
            var scene=EditorSceneManager.NewPreviewScene();
            try
            {
                var results=new System.Collections.Generic.List<Model>();
                foreach(string id in new[]{"bayun","car"})
                {
                    var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DevGame/S4/Content/ActorsVehicles/v2/Models/"+id+".fbx");
                    if(source==null)throw new InvalidOperationException("S4_AXIS_IMPORTED_MODEL_MISSING");
                    var model=(GameObject)PrefabUtility.InstantiatePrefab(source,scene);
                    results.Add(new Model{id=id,rootScale=model.transform.localScale,rootEuler=model.transform.eulerAngles,
                        points=model.GetComponentsInChildren<Transform>(true).Where(t=>new[]{"AimPivot","Head","Spine","Eye_00","Seat_00","WheelAnchor_00","Wheel_00","CargoAnchor"}.Contains(t.name)).Select(t=>new Point{name=t.name,position=t.position,forward=t.forward,up=t.up,localScale=t.localScale,euler=t.eulerAngles}).ToArray()});
                    UnityEngine.Object.DestroyImmediate(model);
                }
                string path=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../../work/s4-integration/"+filename));
                using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write);using var writer=new StreamWriter(file);writer.Write(JsonUtility.ToJson(new Report{models=results.ToArray()},true));
            }
            finally{EditorSceneManager.ClosePreviewScene(scene);}
        }
    }
}
