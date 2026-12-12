using System;
using System.Collections.Generic;
using System.IO;
using DevGame.V01.Presentation;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
namespace DevGame.V01.CharacterNetworkSlice.EditorTools
{
    /// <summary>Раздельные первичные residual R6 и независимая цель до изменения позы.</summary>
    public static class ForwardR7Authoring
    {
        private const string Output="/Users/vokinsilok/DevGame/work/v01/character-presentation/r7/";
        private static readonly float[] Phases = { .01f, .08f, .14f, .2f, .3f, .45f, .51f, .58f, .64f, .7f, .8f, .95f };
        public static void Matrix()
        {
            string attempt = Environment.GetEnvironmentVariable("DEVGAME_R7_ATTEMPT") ?? "1", path = Output + "matrix-" + attempt + ".json";
            if (File.Exists(path)) throw new InvalidOperationException("CHAR_R7_RESULT_EXISTS");
            var profile = AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>("Assets/DevGame/V01/CharacterNetworkSlice/R5/MaleR5.asset");
            var rows = new List<object>(); var summaries = new List<object>(); var baseline = new List<object>();
            foreach (float slope in new[] { 0f, 4f })
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube); floor.layer = 8; floor.transform.position = new Vector3(30, 2.5f, 60); floor.transform.localScale = new Vector3(300, 1, 300); floor.transform.rotation = Quaternion.Euler(slope, 65, 0);
                Vector3 normal = floor.transform.up, point = floor.transform.position + normal * .5f;
                var actor = new GameObject("R7 probe actor"); actor.transform.SetPositionAndRotation(new Vector3(30, 3.08f, 60), Quaternion.Euler(0, 65, 0));
                var mount = new GameObject("Mount"); mount.transform.SetParent(actor.transform, false); mount.transform.localPosition = profile.mountOffset;
                var model = UnityEngine.Object.Instantiate(profile.modelPrefab, mount.transform, false); var animator = model.GetComponentInChildren<Animator>();
                Physics.SyncTransforms();
                using (var old = new R5BaselineDriver(animator, profile.forwardPose))
                {
                    var input = new ForwardPoseInput(); float requested = 0, drift = 0;
                    for (int n = 0; n < 900; n++)
                    {
                        float t = n / 60f, raw = t < 1 ? 0 : t < 3 ? 1.75f : t < 6 ? 3.5f : t < 9 ? 4.75f : t < 12 ? 6 : 0;
                        Move(actor, raw, point, normal); input.Step(actor.transform.position, actor.transform.forward, 1 / 60f, true); old.Evaluate(input.Speed, 1 / 60f);
                        requested = Mathf.Max(requested, old.MaximumRequestedCorrection);
                        for (int side = 0; side < 2; side++) if (old.IsLocked(side))
                        {
                            float lp = Mathf.Repeat(old.Frame.Phase + side * .5f, 1), stance = old.Frame.RunWeight > 0 ? 1f / 6 : .28f;
                            if (lp >= .025f && lp <= stance - .025f) drift = Mathf.Max(drift, Vector3.ProjectOnPlane(old.Contact(side) - old.WorldLock(side), normal).magnitude);
                        }
                    }
                    baseline.Add(new { slope, requested, centralDrift = drift, expectedFailure = requested > .12f && drift > .002f });
                }
                using (var driver = new ForwardPoseDriver(animator, profile.forwardPose))
                {
                    foreach (float speed in new[] { 1.75f, 3.5f, 4.75f, 6f }) foreach (float stopPhase in Phases)
                    {
                        driver.Reset(); actor.transform.position = new Vector3(30, 3.08f, 60); var input = new ForwardPoseInput(); input.Step(actor.transform.position, actor.transform.forward, 1 / 60f, true);
                        int warm = 0; float prior = 0;
                        do { prior = driver.Frame.Phase; Move(actor, speed, point, normal); input.Step(actor.transform.position, actor.transform.forward, 1 / 60f, true); driver.Evaluate(input.RawSpeed, input.Speed, input.Displacement, 1 / 60f); warm++; }
                        while (warm < 180 || !(prior <= stopPhase && driver.Frame.Phase >= stopPhase) && warm < 300);
                        float startPhase = driver.Frame.Phase, requested = 0, applied = 0, drift = 0, minSole = float.PositiveInfinity, reach = 0; var initial = new[] { driver.IsLocked(0), driver.IsLocked(1) }; var previousLock = (bool[])initial.Clone(); int plants = 0, releases = 0;
                        for (int n = 0; n < 120; n++)
                        {
                            input.Step(actor.transform.position, actor.transform.forward, 1 / 60f, true); var root = actor.transform.position; driver.Evaluate(input.RawSpeed, input.Speed, input.Displacement, 1 / 60f);
                            if (root != actor.transform.position) throw new InvalidOperationException("CHAR_R7_ROOT_CHANGED");
                            requested = Mathf.Max(requested, driver.MaximumRequestedCorrection); applied = Mathf.Max(applied, driver.MaximumAppliedCorrection); reach = Mathf.Max(reach, driver.MaximumReachError);
                            for (int side = 0; side < 2; side++)
                            {
                                bool locked = driver.IsLocked(side); if (locked && !previousLock[side]) plants++; if (!locked && previousLock[side]) releases++; previousLock[side] = locked;
                                float low = driver.SolePlaneDistance(side); if (float.IsFinite(low)) minSole = Mathf.Min(minSole, low);
                                // Любая текущая опора проверяется; начальный envelope достигает полной опоры за 40мс.
                                if (locked && n >= 3) drift = Mathf.Max(drift, Vector3.ProjectOnPlane(driver.Contact(side) - driver.WorldLock(side), normal).magnitude);
                            }
                            rows.Add(new { slope, speed, stopPhase, startPhase, n, raw = input.RawSpeed, displacement = input.Displacement, filtered = input.Speed, transition = driver.Transition, seconds = driver.StopSeconds, phase = driver.Frame.Phase, mode = driver.Frame.Mode.ToString(), requested = driver.MaximumRequestedCorrection, applied = driver.MaximumAppliedCorrection, reach = driver.MaximumReachError, leftLocked = driver.IsLocked(0), rightLocked = driver.IsLocked(1), leftContact = driver.Contact(0), rightContact = driver.Contact(1), leftAnchor = driver.WorldLock(0), rightAnchor = driver.WorldLock(1) });
                        }
                        summaries.Add(new { slope, speed, stopPhase, startPhase, initialLeft = initial[0], initialRight = initial[1], plants, releases, maxRequested = requested, maxApplied = applied, maxReach = reach, minSole, supportDrift = drift, idle = driver.Frame.Mode == PresentationMode.Idle, passed = requested <= .12001f && applied <= .12001f && drift <= .002f && reach <= .005f && minSole >= -.008f });
                    }

                }
                UnityEngine.Object.DestroyImmediate(actor); UnityEngine.Object.DestroyImmediate(floor);
            }
            File.WriteAllText(path, JsonConvert.SerializeObject(new { unity = Application.unityVersion, fps = 60, rawDisplacement = "actual root6-to0 with tau0.10 preserved", baseline, summaries, rows, limitation = "rigid prepared sole proxies; not full skin/native FPS/QA/owner acceptance" }, Formatting.Indented, new JsonSerializerSettings { ReferenceLoopHandling = ReferenceLoopHandling.Ignore }));
            Debug.Log("CHAR_R7_PROBE_COMPLETE");
        }
        public static void Trace()
        {
            string path=Output+"trace-r6.json";if(File.Exists(path))throw new InvalidOperationException("CHAR_R7_RESULT_EXISTS");
            var profile=AssetDatabase.LoadAssetAtPath<CharacterPresentationProfile>("Assets/DevGame/V01/CharacterNetworkSlice/R5/MaleR5.asset");
            var rows=new List<object>();var summaries=new List<object>();
            foreach(float slope in new[]{0f,4f})
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.layer=8;floor.transform.position=new Vector3(30,2.5f,60);floor.transform.localScale=new Vector3(300,1,300);floor.transform.rotation=Quaternion.Euler(slope,65,0);
                Vector3 normal=floor.transform.up,point=floor.transform.position+normal*.5f;
                var actor=new GameObject("R7 trace actor");actor.transform.SetPositionAndRotation(new Vector3(30,3.08f,60),Quaternion.Euler(0,65,0));
                var mount=new GameObject("Mount");mount.transform.SetParent(actor.transform,false);mount.transform.localPosition=profile.mountOffset;
                var model=UnityEngine.Object.Instantiate(profile.modelPrefab,mount.transform,false);var animator=model.GetComponentInChildren<Animator>();Physics.SyncTransforms();
                // Повторяем baseline и предыдущие cases: clock/поза перед Reset совпадают с первичным R6.
                using(var old=new R5BaselineDriver(animator,profile.forwardPose))
                {
                    var input=new ForwardPoseInput();for(int n=0;n<900;n++){float t=n/60f,raw=t<1?0:t<3?1.75f:t<6?3.5f:t<9?4.75f:t<12?6:0;Move(actor,raw,point,normal);input.Step(actor.transform.position,actor.transform.forward,1/60f,true);old.Evaluate(input.Speed,1/60f);}
                }
                using(var driver=new ForwardR7TraceDriver(animator,profile.forwardPose))
                {
                    foreach(float speed in new[]{1.75f,3.5f,4.75f,6f})foreach(float stopPhase in new[]{.01f,.08f,.14f,.2f,.3f,.45f,.51f,.58f,.64f,.7f,.8f,.95f})
                    {
                        driver.Trace=null;driver.Reset();actor.transform.position=new Vector3(30,3.08f,60);var input=new ForwardPoseInput();input.Step(actor.transform.position,actor.transform.forward,1/60f,true);int warm=0;float prior=0;
                        do{prior=driver.Frame.Phase;Move(actor,speed,point,normal);input.Step(actor.transform.position,actor.transform.forward,1/60f,true);driver.Evaluate(input.RawSpeed,input.Speed,input.Displacement,1/60f);warm++;}while(warm<180||!(prior<=stopPhase&&driver.Frame.Phase>=stopPhase)&&warm<300);
                        bool capture=speed==4.75f&&stopPhase==.7f;float startPhase=driver.Frame.Phase,maxReach=0;
                        for(int n=0;n<120;n++)
                        {
                            var passes=capture?new List<object>():null;if(capture)driver.Trace=passes.Add;
                            input.Step(actor.transform.position,actor.transform.forward,1/60f,true);var root=actor.transform.position;driver.Evaluate(input.RawSpeed,input.Speed,input.Displacement,1/60f);if(root!=actor.transform.position)throw new InvalidOperationException("CHAR_R7_ROOT_CHANGED");
                            maxReach=Mathf.Max(maxReach,driver.MaximumReachError);
                            if(capture)rows.Add(new{slope,speed,stopPhase,startPhase,n,seconds=driver.StopSeconds,transition=driver.Transition,raw=input.RawSpeed,filtered=input.Speed,requested=driver.MaximumRequestedCorrection,applied=driver.MaximumAppliedCorrection,reach=driver.MaximumReachError,passes});
                        }
                        if(capture)summaries.Add(new{slope,speed,stopPhase,startPhase,maxReach});
                    }
                }
                UnityEngine.Object.DestroyImmediate(actor);UnityEngine.Object.DestroyImmediate(floor);
            }
            File.WriteAllText(path,JsonConvert.SerializeObject(new{unity=Application.unityVersion,summaries,rows},Formatting.Indented,new JsonSerializerSettings{ReferenceLoopHandling=ReferenceLoopHandling.Ignore}));Debug.Log("CHAR_R7_TRACE_COMPLETE");
        }
        private static void Move(GameObject actor,float speed,Vector3 point,Vector3 normal)
        {Vector3 p=actor.transform.position+actor.transform.forward*speed/60f;p.y=point.y-(normal.x*(p.x-point.x)+normal.z*(p.z-point.z))/normal.y+.08f;actor.transform.position=p;}
    }
}
