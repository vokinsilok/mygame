using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using DevGame.S1;
using Newtonsoft.Json.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;
using static DevGame.S4.SceneAuthoring.S4SceneAuthoringShared;

namespace DevGame.S4.SceneAuthoring
{
    public static partial class S4SceneBindingsCreateNew
    {
        static S4WorldPropBinding[] CreateProps(Transform parent,S4PopulationDenBinding[] dens,Scene scratch,JObject receipt)
        {
            var root=Child(parent,"S4WorldPropDataAnchors",Vector3.zero);var result=new List<S4WorldPropBinding>();var evidence=new JArray();
            var metal=Material(SceneOutput+"/Materials/props-painted-steel.mat",new Color(.18f,.24f,.17f),.68f,.25f);
            var stone=Material(SceneOutput+"/Materials/props-fired-clay.mat",new Color(.33f,.20f,.13f),0,.08f);
            string[] names={"jerrycan","toolbox","brick"};float[] masses={12,5,2.4f};Vector3[] dimensions={new Vector3(.32f,.48f,.18f),new Vector3(.44f,.22f,.25f),new Vector3(.24f,.12f,.12f)};
            var targets=new[]{dens.Single(d=>d.Profile=="poltergeist"),dens.Single(d=>d.Profile=="burer")};
            for(int i=0;i<names.Length;i++)
            {
                string name=names[i],dir=SceneOutput+"/Props/"+name;Mk(dir);var go=new GameObject("S4Physical_"+name);SceneManager.MoveGameObjectToScene(go,scratch);
                try
                {
                    var net=go.AddComponent<NetworkObject>();net.SynchronizeTransform=false;var body=go.AddComponent<Rigidbody>();body.isKinematic=true;body.useGravity=true;body.mass=masses[i];go.AddComponent<S4WorldPropReplica>();
                    var box=go.AddComponent<BoxCollider>();box.size=dimensions[i];var renderers=new List<Renderer[]>();
                    for(int lod=0;lod<2;lod++)
                    {
                        var lodRoot=Child(go.transform,"LOD"+lod,Vector3.zero);lodRoot.localPosition=Vector3.zero;
                        var mesh=lod==0?BevelMesh(dimensions[i],dir+"/body-lod"+lod+".asset"):BoxMesh(dimensions[i],dir+"/body-lod"+lod+".asset");var r=Visual(lodRoot,"Body",mesh,i==2?stone:metal,Vector3.zero).GetComponent<Renderer>();var list=new List<Renderer>{r};
                        if(lod==0&&i<2)
                        {
                            var handleMesh=BoxMesh(new Vector3(dimensions[i].x*.55f,.035f,.04f),dir+"/handle.asset");list.Add(Visual(lodRoot,"LiftHandle",handleMesh,metal,new Vector3(0,dimensions[i].y*.5f+.045f,0)).GetComponent<Renderer>());
                            if(i==0){var capMesh=BoxMesh(new Vector3(.075f,.025f,.07f),dir+"/filler-cap.asset");list.Add(Visual(lodRoot,"FillerCap",capMesh,metal,new Vector3(dimensions[i].x*.32f,dimensions[i].y*.5f+.015f,0)).GetComponent<Renderer>());}
                            else{var latchMesh=BoxMesh(new Vector3(.04f,.06f,.018f),dir+"/latch.asset");list.Add(Visual(lodRoot,"FrontLatch",latchMesh,metal,new Vector3(0,.015f,dimensions[i].z*.5f+.01f)).GetComponent<Renderer>());}
                        }
                        renderers.Add(list.ToArray());
                    }
                    var lodGroup=go.AddComponent<LODGroup>();lodGroup.SetLODs(new[]{new LOD(.12f,renderers[0]),new LOD(.01f,renderers[1])});lodGroup.RecalculateBounds();
                    string prefabPath=dir+"/"+name+".prefab";var prefab=PrefabUtility.SaveAsPrefabAsset(go,prefabPath);AssetDatabase.SaveAssets();
                    string evidencePath=dir+"/collision-lod.json";var ev=new JObject{{"model",name},{"licence","original DevGame geometry; project-owned"},{"units","metres / Y up / root identity"},{"collision","one box, kinematic Rigidbody, gravity enabled"},{"size",JObject.FromObject(new{x=dimensions[i].x,y=dimensions[i].y,z=dimensions[i].z})},{"massKg",masses[i]},{"lods",JArray.FromObject(renderers.Select((rs,l)=>new{lod=l,triangles=rs.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3)}))}};Json(evidencePath,ev);
                    foreach(var den in targets)
                    {
                        // Sampled migration point is already clear. Small prop offset is sampled again, preserving measured navigation elevation.
                        Vector3 p;using(var navigation=new NavigationLease(Read(RuntimeManifest),den.Origin.position))
                        {Require(NavMeshSample(den.Migration[i%den.Migration.Length].position+new Vector3(2+i,0,1),out p),"S4_SCENE_PROP_NAV_SAMPLE");}
                        using(var collision=new CollisionLease(Read(RuntimeManifest),p))
                        {var ground=Ground(collision.Colliders,p);p=ground.point+Vector3.up*(dimensions[i].y/2+.025f);Require(BoxClear(collision.Colliders,p,dimensions[i]/2,Quaternion.identity),"S4_SCENE_PROP_SOLID_CLEARANCE");}
                        var spawn=Child(root,den.Profile+"-"+name,p);
                        result.Add(new S4WorldPropBinding{AuthoredId=Id("prop:"+den.Profile+":"+name).ToString(),ModelId=Id("prop-model:"+name).ToString(),ModelSha256=Hash(Full(prefabPath)),CollisionLodEvidenceSha256=Hash(Full(evidencePath)),Provenance="Original DevGame editable mesh assets generated by S4ScenePresentationAssets; own materials; no external model",Prefab=prefab,Spawn=spawn,Mass=masses[i],Radius=dimensions[i].magnitude*.5f+.1f});
                    }
                    evidence.Add(ev);
                }
                finally{Object.DestroyImmediate(go);}
            }
            receipt["worldProps"]=evidence;receipt["worldPropInstances"]=result.Count;return result.ToArray();
        }
        static Mesh BevelMesh(Vector3 size,string path)
        {
            var vertices=new List<Vector3>();var uv=new List<Vector2>();var triangles=new List<int>();Vector3 half=size/2;float bevel=Mathf.Min(size.x,Mathf.Min(size.y,size.z))*.12f;
            foreach(var normal in new[]{Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.forward,Vector3.back})
            {
                Vector3 u=Vector3.Cross(normal,Mathf.Abs(normal.y)>.5f?Vector3.forward:Vector3.up),v=Vector3.Cross(normal,u);int start=vertices.Count;
                for(int y=0;y<3;y++)for(int x=0;x<3;x++)
                {Vector3 raw=Vector3.Scale(normal+u*(x-1)+v*(y-1),half);Vector3 q=new Vector3(Mathf.Clamp(raw.x,-half.x+bevel,half.x-bevel),Mathf.Clamp(raw.y,-half.y+bevel,half.y-bevel),Mathf.Clamp(raw.z,-half.z+bevel,half.z-bevel));vertices.Add(q+(raw-q).normalized*bevel);uv.Add(new Vector2(x*.5f,y*.5f));}
                for(int y=0;y<2;y++)for(int x=0;x<2;x++){int a=start+y*3+x;triangles.AddRange(new[]{a,a+1,a+4,a,a+4,a+3});}
            }
            var mesh=new Mesh{name=Path.GetFileNameWithoutExtension(path)};mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,path);return mesh;
        }
        static bool NavMeshSample(Vector3 point,out Vector3 position){bool ok=UnityEngine.AI.NavMesh.SamplePosition(point,out var hit,4,UnityEngine.AI.NavMesh.AllAreas);position=hit.position;return ok;}
        static void CreateWeather(S1Game game,JObject receipt)
        {
            var climate=Add<S4ClimatePresentation>(game.gameObject);climate.enabled=false;
            climate.Sun=RenderSettings.sun;
            if(climate.Sun==null){var sun=new GameObject("S4Sun");sun.transform.SetParent(game.transform,false);climate.Sun=sun.AddComponent<Light>();climate.Sun.type=LightType.Directional;climate.Sun.shadows=LightShadows.Soft;RenderSettings.sun=climate.Sun;}
            var flash=new GameObject("S4Lightning");flash.transform.SetParent(game.transform,false);climate.Lightning=flash.AddComponent<Light>();climate.Lightning.type=LightType.Directional;climate.Lightning.color=new Color(.74f,.84f,1);climate.Lightning.intensity=3;climate.Lightning.enabled=false;
            var fx=Child(game.transform,"S4LocalWeatherEmitters",Vector3.zero);var particleShader=Shader.Find("DevGame/S4/WeatherParticle");Require(particleShader!=null,"S4_SCENE_WEATHER_SHADER");
            var rainMat=ParticleMaterial("rain",particleShader,false);var snowMat=ParticleMaterial("snow",particleShader,true);
            climate.Rain=Precipitation(fx,"Rain",false,rainMat);climate.Snow=Precipitation(fx,"Snow",true,snowMat);
            AudioClip rain=WriteAudio("rain-loop",3,0),wind=WriteAudio("wind-loop",5,1),thunder=WriteAudio("thunder",3.4f,2);
            climate.RainLoop=Audio(fx,"RainAudio",rain,true);climate.RainLoop.volume=0;climate.WindLoop=Audio(fx,"WindAudio",wind,true);climate.WindLoop.volume=0;var thunderSource=Audio(fx,"ThunderAudio",thunder,false);
            var follow=Add<S4WeatherPresentationAnchor>(game.gameObject);follow.Game=game;follow.EmitterRoot=fx;follow.Climate=climate;follow.Thunder=thunderSource;
            var zone=Add<S4ZonePresentation>(game.gameObject);zone.enabled=false;zone.PermanentWarning=Audio(game.transform,"ZonePermanentWarning",WriteAudio("warning-loop",1,3),true);zone.DetectorBeep=Audio(game.transform,"ZoneDetector",WriteAudio("detector-beep",.12f,4),false);zone.EmissionWarning=Audio(game.transform,"ZoneEmission",WriteAudio("emission-warning",1.2f,5),false);zone.PsiWarning=Audio(game.transform,"ZonePsi",WriteAudio("psi-warning",1,6),false);
            CreateFamilyPresentationAssets(zone,game,receipt);
            receipt["weather"]=new JObject{{"sun",climate.Sun.name},{"rain",climate.Rain.name},{"snow",climate.Snow.name},{"audioProvenance","original deterministic synthesis; WAV PCM16 22050 Hz; no external recordings"},{"visibility","owner-private server geometryReady/roof + current admitted surface camera"},{"authority","presentation only; no client shelter raycast"}};
        }
        static Material ParticleMaterial(string name,Shader shader,bool snow)
        {
            const int size=64;var texture=new Texture2D(size,size,TextureFormat.RGBA32,false);for(int y=0;y<size;y++)for(int x=0;x<size;x++)
            {float dx=(x+.5f-size/2f)/(size/2f),dy=(y+.5f-size/2f)/(size/2f);float alpha=snow?Mathf.Pow(Mathf.Clamp01(1-Mathf.Sqrt(dx*dx+dy*dy)),1.5f):Mathf.Pow(Mathf.Clamp01(1-Mathf.Abs(dx)*6),1.5f)*Mathf.Clamp01(1-Mathf.Abs(dy));texture.SetPixel(x,y,new Color(.83f,.9f,1,alpha));}
            texture.Apply();string path=SceneOutput+"/Weather/"+name+".png";File.WriteAllBytes(Full(path),texture.EncodeToPNG());Object.DestroyImmediate(texture);AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);var importer=(TextureImporter)AssetImporter.GetAtPath(path);importer.textureType=TextureImporterType.Default;importer.alphaIsTransparency=true;importer.wrapMode=TextureWrapMode.Clamp;importer.SaveAndReimport();
            var material=new Material(shader){name="S4"+name};material.SetTexture("_MainTex",AssetDatabase.LoadAssetAtPath<Texture2D>(path));material.SetColor("_Color",snow?new Color(.95f,.97f,1,.65f):new Color(.63f,.73f,.82f,.32f));AssetDatabase.CreateAsset(material,SceneOutput+"/Weather/"+name+".mat");return material;
        }
        static ParticleSystem Precipitation(Transform parent,string name,bool snow,Material material)
        {
            var node=new GameObject(name);node.transform.SetParent(parent,false);var ps=node.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);var main=ps.main;main.playOnAwake=false;main.loop=true;main.simulationSpace=ParticleSystemSimulationSpace.World;main.maxParticles=snow?1800:3000;main.startLifetime=snow?6:.8f;main.startSpeed=0;main.startSize=snow?.07f:.035f;main.startColor=Color.white;
            var emission=ps.emission;emission.rateOverTime=0;emission.enabled=false;var shape=ps.shape;shape.shapeType=ParticleSystemShapeType.Box;shape.scale=new Vector3(30,1,30);var velocity=ps.velocityOverLifetime;velocity.enabled=true;velocity.space=ParticleSystemSimulationSpace.World;velocity.y=snow?-3:-23;velocity.x=new ParticleSystem.MinMaxCurve(snow?-.6f:-.1f,snow?.6f:.1f);
            var renderer=ps.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=material;renderer.renderMode=snow?ParticleSystemRenderMode.Billboard:ParticleSystemRenderMode.Stretch;renderer.velocityScale=snow?0:.04f;renderer.lengthScale=snow?1:3;renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;renderer.enabled=false;return ps;
        }
        static AudioSource Audio(Transform parent,string name,AudioClip clip,bool loop)
        {var go=new GameObject(name);go.transform.SetParent(parent,false);var a=go.AddComponent<AudioSource>();a.clip=clip;a.playOnAwake=false;a.loop=loop;a.spatialBlend=0;a.volume=.7f;return a;}
        static AudioClip WriteAudio(string name,float seconds,int kind)
        {
            const int rate=22050;int samples=Mathf.RoundToInt(seconds*rate);var rng=new System.Random(95170+kind);float low=0,slow=0;string path=SceneOutput+"/Weather/"+name+".wav";
            using(var stream=File.Create(Full(path)))using(var w=new BinaryWriter(stream))
            {
                w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));w.Write(36+samples*2);w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(rate);w.Write(rate*2);w.Write((short)2);w.Write((short)16);w.Write(System.Text.Encoding.ASCII.GetBytes("data"));w.Write(samples*2);
                for(int i=0;i<samples;i++)
                {float t=i/(float)rate,noise=(float)rng.NextDouble()*2-1;low=Mathf.Lerp(low,noise,kind==1?.015f:.09f);slow=Mathf.Lerp(slow,noise,.002f);float edge=Mathf.Min(1,Mathf.Min(t,seconds-t)/.04f),value;
                    if(kind==0)value=(noise*.25f+low*.3f)*edge;else if(kind==1)value=(low*2.5f+slow*3)*( .65f+.2f*Mathf.Sin(t*2*Mathf.PI/seconds))*edge;else if(kind==2)value=(low*2+noise*.18f)*Mathf.Exp(-t*.9f)*edge;else{float frequency=kind==3?720:kind==4?1600:kind==5?380:520;value=Mathf.Sin(t*2*Mathf.PI*frequency)*.22f*edge*(kind==3?.5f+.5f*Mathf.Sin(t*2*Mathf.PI*4):1);}
                    w.Write((short)(Mathf.Clamp(value,-.95f,.95f)*32767));}
            }
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);var importer=(AudioImporter)AssetImporter.GetAtPath(path);var settings=importer.defaultSampleSettings;settings.loadType=AudioClipLoadType.DecompressOnLoad;settings.compressionFormat=AudioCompressionFormat.PCM;importer.defaultSampleSettings=settings;importer.SaveAndReimport();return AssetDatabase.LoadAssetAtPath<AudioClip>(path)??throw new InvalidDataException("S4_SCENE_AUDIO_IMPORT:"+path);
        }
    }
}
