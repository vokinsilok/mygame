using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using DevGame.S1;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;
using static DevGame.S4.SceneAuthoring.S4SceneAuthoringShared;

namespace DevGame.S4.SceneAuthoring
{
    public static partial class S4SceneBindingsCreateNew
    {
        const string ZoneAssets=SceneOutput+"/ZoneVisuals";
        static void CreateFamilyPresentationAssets(S4ZonePresentation zone,S1Game game,JObject receipt)
        {
            Mk(ZoneAssets);zone.Game=game;zone.RuntimeVisualRoot=Child(game.transform,"S4AuthorizedZoneVisuals",Vector3.zero);var templates=new List<S4AnomalyFamilyBinding>();var evidence=new JArray();
            var particleShader=Shader.Find("DevGame/S4/WeatherParticle");Require(particleShader!=null,"S4_ZONE_PARTICLE_SHADER");
            string texturePath=ZoneAssets+"/soft-energy.png";var texture=new Texture2D(64,64,TextureFormat.RGBA32,false);for(int y=0;y<64;y++)for(int x=0;x<64;x++){float r=new Vector2((x-31.5f)/31.5f,(y-31.5f)/31.5f).magnitude;texture.SetPixel(x,y,new Color(1,1,1,Mathf.Pow(Mathf.Clamp01(1-r),2)));}texture.Apply();File.WriteAllBytes(Full(texturePath),texture.EncodeToPNG());Object.DestroyImmediate(texture);AssetDatabase.ImportAsset(texturePath,ImportAssetOptions.ForceSynchronousImport);var tex=(TextureImporter)AssetImporter.GetAtPath(texturePath);tex.alphaIsTransparency=true;tex.wrapMode=TextureWrapMode.Clamp;tex.SaveAndReimport();
            foreach(S4AnomalyFamily family in Enum.GetValues(typeof(S4AnomalyFamily)))
            {
                string dir=ZoneAssets+"/"+family;Mk(dir);var root=new GameObject("S4_"+family);var highs=new List<Renderer>();var lows=new List<Renderer>();
                try
                {
                    var material=new Material(particleShader){name=family+"Energy"};material.SetTexture("_MainTex",AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));material.SetColor("_Color",FamilyColor(family));AssetDatabase.CreateAsset(material,dir+"/particles.mat");
                    var core=Material(dir+"/core.mat",FamilyColor(family),family==S4AnomalyFamily.Gravity?.4f:.05f,.4f);core.EnableKeyword("_EMISSION");core.SetColor("_EmissionColor",FamilyColor(family)*(family==S4AnomalyFamily.Electric?1.4f:.35f));
                    Mesh high=FamilyMesh(family,false,dir+"/core-lod0.asset"),low=FamilyMesh(family,true,dir+"/core-lod1.asset");
                    foreach(S4AnomalyPhase phase in Enum.GetValues(typeof(S4AnomalyPhase)))
                    {
                        string name=PhaseName(phase);var node=Child(root.transform,name,Vector3.zero);node.localPosition=Vector3.zero;var ps=node.gameObject.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                        var main=ps.main;main.playOnAwake=false;main.loop=true;main.simulationSpace=ParticleSystemSimulationSpace.Local;main.maxParticles=family==S4AnomalyFamily.Fire?256:family==S4AnomalyFamily.Acid?160:128;main.startLifetime=new ParticleSystem.MinMaxCurve(.3f,phase==S4AnomalyPhase.Rest?.8f:1.4f);main.startSpeed=0;main.startSize=new ParticleSystem.MinMaxCurve(.04f,phase==S4AnomalyPhase.Triggered?.38f:.16f);main.startColor=FamilyColor(family);main.startRotation3D=true;main.startRotationY=new ParticleSystem.MinMaxCurve(0,Mathf.PI*2);
                        var emission=ps.emission;emission.rateOverTime=phase==S4AnomalyPhase.Rest?5:phase==S4AnomalyPhase.Preparing?24:phase==S4AnomalyPhase.Triggered?100:14;var shape=ps.shape;shape.shapeType=ParticleSystemShapeType.Circle;shape.radius=family==S4AnomalyFamily.Gravity?1.8f:family==S4AnomalyFamily.Acid?1.5f:.9f;shape.rotation=new Vector3(90,0,0);
                        var velocity=ps.velocityOverLifetime;velocity.enabled=true;velocity.space=ParticleSystemSimulationSpace.Local;velocity.y=family==S4AnomalyFamily.Fire?2.8f:family==S4AnomalyFamily.Acid?.55f:.1f;if(family==S4AnomalyFamily.Gravity){velocity.orbitalY=phase==S4AnomalyPhase.Triggered?5:2;velocity.radial=phase==S4AnomalyPhase.Preparing?-.8f:.2f;}
                        var color=ps.colorOverLifetime;color.enabled=true;var gradient=new Gradient();gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(FamilyColor(family),1)},new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(.8f,.15f),new GradientAlphaKey(0,1)});color.color=gradient;
                        var renderer=ps.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;renderer.localBounds=new Bounds(Vector3.up*1.5f,Vector3.one*13.2f);
                        if(family==S4AnomalyFamily.Electric||family==S4AnomalyFamily.Gravity){renderer.renderMode=ParticleSystemRenderMode.Mesh;renderer.mesh=low;}else renderer.renderMode=ParticleSystemRenderMode.Billboard;
                        highs.Add(renderer);float scale=phase==S4AnomalyPhase.Rest?.12f:phase==S4AnomalyPhase.Preparing?.3f:phase==S4AnomalyPhase.Triggered?.55f:.2f;
                        var h=Visual(node,"Core_LOD0",high,core,Vector3.up*.12f);h.transform.localScale=Vector3.one*scale;var l=Visual(node,"Core_LOD1",low,core,Vector3.up*.12f);l.transform.localScale=Vector3.one*scale;highs.Add(h.GetComponent<Renderer>());lows.Add(l.GetComponent<Renderer>());node.gameObject.SetActive(false);
                    }
                    var idle=Audio(root.transform,"IdleAudio",FamilyAudio(family,false,dir+"/idle.wav"),true);var trigger=Audio(root.transform,"TriggerAudio",FamilyAudio(family,true,dir+"/trigger.wav"),false);foreach(var audio in new[]{idle,trigger}){audio.spatialBlend=1;audio.minDistance=1;audio.maxDistance=32;audio.rolloffMode=AudioRolloffMode.Linear;audio.volume=audio==idle?.3f:.65f;}
                    var lod=root.AddComponent<LODGroup>();lod.SetLODs(new[]{new LOD(.25f,highs.ToArray()),new LOD(.015f,lows.ToArray())});lod.localReferencePoint=Vector3.up*1.5f;lod.size=13.2f;
                    root.SetActive(false);string prefabPath=dir+"/"+family+".prefab";var prefab=PrefabUtility.SaveAsPrefabAsset(root,prefabPath);var template=new S4AnomalyRig{Root=prefab.transform,Rest=prefab.transform.Find("Rest").GetComponent<ParticleSystem>(),Preparation=prefab.transform.Find("Preparation").GetComponent<ParticleSystem>(),Triggered=prefab.transform.Find("Triggered").GetComponent<ParticleSystem>(),Recovery=prefab.transform.Find("Recovery").GetComponent<ParticleSystem>(),IdleSound=prefab.transform.Find("IdleAudio").GetComponent<AudioSource>(),TriggerSound=prefab.transform.Find("TriggerAudio").GetComponent<AudioSource>(),PreparationParticlesPerSecond=24};templates.Add(new S4AnomalyFamilyBinding{Family=family,Template=template});evidence.Add(new JObject{{"family",family.ToString()},{"prefab",prefabPath},{"prefabSha256",Hash(Full(prefabPath))},{"phaseCount",4},{"maxParticlesPerActivePhase",family==S4AnomalyFamily.Fire?256:family==S4AnomalyFamily.Acid?160:128},{"lodTriangles",new JArray(high.triangles.Length/3,low.triangles.Length/3)},{"audio","original synthesized mono PCM16 / 22050Hz"},{"physicsColliders",0}});
                }
                finally{Object.DestroyImmediate(root);}
            }
            zone.Families=templates.ToArray();zone.RevealedArtifactPrefab=CreateRevealedArtifactPrefab();receipt["anomalyFamilies"]=evidence;receipt["revealedArtifact"]=new JObject{{"prefab",AssetDatabase.GetAssetPath(zone.RevealedArtifactPrefab)},{"source","S1 original ArtifactCluster LOD0/1; assets-source/s1/zastava-pump/PROVENANCE.md"},{"scale",.45},{"authorization","only PhysicalArtifacts visible projection; no renderer for DetectorSignals"},{"chargeOrEffectInferred",false}};Json(ZoneAssets+"/CONTENT-RECEIPT.json",new JObject{{"schema","devgame-s4-zone-visuals-v1"},{"families",evidence.DeepClone()},{"artifact",receipt["revealedArtifact"].DeepClone()},{"status","Editor authored; not game/art PASS"},{"hiddenPositionsInferred",false}});
        }
        static string PhaseName(S4AnomalyPhase phase)=>phase==S4AnomalyPhase.Preparing?"Preparation":phase==S4AnomalyPhase.Recovering?"Recovery":phase.ToString();
        static Color FamilyColor(S4AnomalyFamily f)=>f==S4AnomalyFamily.Fire?new Color(1,.28f,.035f,.75f):f==S4AnomalyFamily.Gravity?new Color(.36f,.48f,.48f,.6f):f==S4AnomalyFamily.Acid?new Color(.4f,.9f,.08f,.65f):new Color(.18f,.56f,1,.8f);
        static GameObject CreateRevealedArtifactPrefab()
        {
            string dir=ZoneAssets+"/RevealedArtifact";Mk(dir);var root=new GameObject("S4RevealedArtifact");var renderers=new List<Renderer[]>();
            try
            {
                var material=Material(dir+"/mineral.mat",new Color(.39f,.32f,.18f),.22f,.55f);
                for(int lod=0;lod<2;lod++)
                {
                    string source="Assets/DevGame/S1/Content/Models/ArtifactCluster_LOD"+lod+".obj";var model=AssetDatabase.LoadAssetAtPath<GameObject>(source);Require(model!=null,"S4_ARTIFACT_SOURCE_MODEL:"+source);var meshes=model.GetComponentsInChildren<MeshFilter>(true);Require(meshes.Length>0,"S4_ARTIFACT_SOURCE_REAL_MESH");var nodes=new List<Renderer>();int index=0;
                    foreach(var filter in meshes){var mesh=Object.Instantiate(filter.sharedMesh);var matrix=filter.transform.localToWorldMatrix;mesh.vertices=mesh.vertices.Select(v=>matrix.MultiplyPoint3x4(v)*.45f).ToArray();mesh.RecalculateBounds();mesh.RecalculateNormals();mesh.RecalculateTangents();AssetDatabase.CreateAsset(mesh,dir+"/lod"+lod+"-"+(index++)+".asset");nodes.Add(Visual(root.transform,"LOD"+lod+"_"+index,mesh,material,Vector3.zero).GetComponent<Renderer>());}renderers.Add(nodes.ToArray());
                }
                Require(renderers[1].Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length)<renderers[0].Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length),"S4_ARTIFACT_REAL_REDUCED_LOD");var group=root.AddComponent<LODGroup>();group.SetLODs(new[]{new LOD(.05f,renderers[0]),new LOD(.005f,renderers[1])});group.RecalculateBounds();return PrefabUtility.SaveAsPrefabAsset(root,dir+"/RevealedArtifact.prefab");
            }
            finally{Object.DestroyImmediate(root);}
        }
        static Mesh FamilyMesh(S4AnomalyFamily family,bool low,string path)
        {
            var vertices=new List<Vector3>();var triangles=new List<int>();
            if(family==S4AnomalyFamily.Gravity||family==S4AnomalyFamily.Acid)
            {
                int count=low?8:24,sides=low?3:5;float radius=family==S4AnomalyFamily.Gravity?1.6f:1.1f,tube=family==S4AnomalyFamily.Gravity?.06f:.13f;
                for(int i=0;i<count;i++)for(int j=0;j<sides;j++){float a=i*Mathf.PI*2/count,b=j*Mathf.PI*2/sides;vertices.Add(new Vector3(Mathf.Cos(a)*(radius+Mathf.Cos(b)*tube),Mathf.Sin(b)*tube,Mathf.Sin(a)*(radius+Mathf.Cos(b)*tube)));}
                for(int i=0;i<count;i++)for(int j=0;j<sides;j++){int a=i*sides+j,b=((i+1)%count)*sides+j,c=((i+1)%count)*sides+(j+1)%sides,d=i*sides+(j+1)%sides;triangles.AddRange(new[]{a,c,b,a,d,c});}
            }
            else if(family==S4AnomalyFamily.Fire)
            {
                int sides=low?4:10;vertices.Add(new Vector3(.12f,2,0));vertices.Add(new Vector3(0,-.12f,0));for(int i=0;i<sides;i++){float angle=i*Mathf.PI*2/sides;vertices.Add(new Vector3(Mathf.Cos(angle)*.35f,.25f,Mathf.Sin(angle)*.35f));}for(int i=0;i<sides;i++){int a=2+i,b=2+(i+1)%sides;triangles.AddRange(new[]{0,a,b,1,b,a});}
            }
            else
            {
                int segments=low?4:12;for(int i=0;i<=segments;i++){float y=i/(float)segments*2;float x=(i%2==0?-.28f:.28f)*(i==0||i==segments?.1f:1);vertices.Add(new Vector3(x-.028f,y,0));vertices.Add(new Vector3(x+.028f,y,0));vertices.Add(new Vector3(x,y,.045f));}for(int i=0;i<segments;i++)for(int side=0;side<3;side++){int a=i*3+side,b=i*3+(side+1)%3,c=(i+1)*3+side,d=(i+1)*3+(side+1)%3;triangles.AddRange(new[]{a,b,d,a,d,c});}
            }
            var mesh=new Mesh{name=family+(low?"_LOD1":"_LOD0")};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.uv=vertices.Select(v=>new Vector2(v.x,v.y)).ToArray();mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,path);return mesh;
        }
        static AudioClip FamilyAudio(S4AnomalyFamily family,bool trigger,string path)
        {
            const int rate=22050;float duration=trigger?1.1f:2;int count=Mathf.RoundToInt(duration*rate);var rng=new System.Random(8671+(int)family*10+(trigger?1:0));float low=0;
            using(var stream=File.Create(Full(path)))using(var w=new BinaryWriter(stream))
            {w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));w.Write(36+count*2);w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(rate);w.Write(rate*2);w.Write((short)2);w.Write((short)16);w.Write(System.Text.Encoding.ASCII.GetBytes("data"));w.Write(count*2);for(int i=0;i<count;i++){float t=i/(float)rate,n=(float)rng.NextDouble()*2-1;low=Mathf.Lerp(low,n,.05f);float value=family==S4AnomalyFamily.Fire?n*.22f+low*.8f:family==S4AnomalyFamily.Gravity?Mathf.Sin(t*2*Mathf.PI*48)*(.22f+.1f*Mathf.Sin(t*2*Mathf.PI*3)):family==S4AnomalyFamily.Acid?Mathf.Sin(t*2*Mathf.PI*(160+50*Mathf.Sin(t*2*Mathf.PI*5)))*.22f+low*.4f:(n*.25f+Mathf.Sin(t*2*Mathf.PI*1200)*.1f)*(Mathf.Sin(t*2*Mathf.PI*13)>.3f?1:.1f);float edge=Mathf.Min(1,Mathf.Min(t,duration-t)/.035f);if(trigger)value*=Mathf.Exp(-t*1.8f)*1.6f;w.Write((short)(Mathf.Clamp(value*edge,-.9f,.9f)*32767));}}
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);var importer=(AudioImporter)AssetImporter.GetAtPath(path);var settings=importer.defaultSampleSettings;settings.loadType=AudioClipLoadType.DecompressOnLoad;settings.compressionFormat=AudioCompressionFormat.PCM;importer.defaultSampleSettings=settings;importer.SaveAndReimport();return AssetDatabase.LoadAssetAtPath<AudioClip>(path)??throw new InvalidDataException("S4_FAMILY_AUDIO_IMPORT");
        }
    }
}
