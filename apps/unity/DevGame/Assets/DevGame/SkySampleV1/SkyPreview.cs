using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;

namespace DevGame.SkySampleV1
{
    /// <summary>Локальный художественный sample. Не серверные часы, не networking и не канон географии.</summary>
    public sealed class SkyPreview : MonoBehaviour
    {
        public Material skyMaterial;
        public Light sunlight;
        public Camera observer;
        public bool clouds=true;
        public double testLatitude=39.742476,testLongitude=-105.1786;
        public string testUtc="2003-10-17T22:00:00Z";
        private Material instance;
        private Material previousSky;
        private double start,last,clockSeconds,nextCapture,nextMetric;
        private DateTime anchor;
        private Vector2 lower,upper;
        private string output,mode="calm";
        private int frame;
        private float weather;
        private readonly FrameTiming[] timing=new FrameTiming[1];
        private readonly List<string> captures=new List<string>();
        private bool recording;
        public static Vector3 SolarDirection(DateTime utc,double latitude,double longitude)
        {
            // Низкопорядковые уравнения NOAA: без рефракции/рельефа, направление ENU с +Z на север.
            double hour=utc.TimeOfDay.TotalHours;
            double g=2*Math.PI/(DateTime.IsLeapYear(utc.Year)?366:365)*(utc.DayOfYear-1+(hour-12)/24);
            double equation=229.18*(.000075+.001868*Math.Cos(g)-.032077*Math.Sin(g)-.014615*Math.Cos(2*g)-.040849*Math.Sin(2*g));
            double decl=.006918-.399912*Math.Cos(g)+.070257*Math.Sin(g)-.006758*Math.Cos(2*g)+.000907*Math.Sin(2*g)-.002697*Math.Cos(3*g)+.00148*Math.Sin(3*g);
            double h=(hour*60+equation+4*longitude)/4*Math.PI/180-Math.PI;
            double lat=latitude*Math.PI/180;
            return new Vector3((float)(-Math.Cos(decl)*Math.Sin(h)),(float)(Math.Sin(lat)*Math.Sin(decl)+Math.Cos(lat)*Math.Cos(decl)*Math.Cos(h)),(float)(Math.Cos(lat)*Math.Sin(decl)-Math.Sin(lat)*Math.Cos(decl)*Math.Cos(h))).normalized;
        }
        private void Start()
        {
            previousSky=RenderSettings.skybox;instance=new Material(skyMaterial);RenderSettings.skybox=instance;
            mode=Argument("-skyMode")??"calm";output=Argument("-skyOutput");recording=output!=null;
            clouds=mode!="baseline" && mode!="profileclear";
            anchor=DateTime.Parse(testUtc,CultureInfo.InvariantCulture,DateTimeStyles.AdjustToUniversal);
            if(recording){Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"metrics.csv"),"seconds,frame_ms,cpu_ms,gpu_ms,allocated_bytes,weather,sun_y\n");}
            if(mode=="shelter")observer.transform.position=Quaternion.Euler(0,-115,0)*new Vector3(8,1.6f,6);
            if(mode=="air500")observer.transform.position=new Vector3(0,500,0);
            if(mode=="zenith")observer.transform.rotation=Quaternion.Euler(-75,-115,0);
            if(mode=="horizon")observer.transform.rotation=Quaternion.Euler(-1,-115,0);
            if(recording)File.WriteAllText(Path.Combine(output,"environment.json"),JsonUtility.ToJson(new EnvironmentReport {device=SystemInfo.graphicsDeviceName,api=SystemInfo.graphicsDeviceType.ToString(),cpu=SystemInfo.processorType,memoryMb=SystemInfo.systemMemorySize,width=Screen.width,height=Screen.height,quality=QualitySettings.names[QualitySettings.GetQualityLevel()],antiAliasing=QualitySettings.antiAliasing,shadowDistance=QualitySettings.shadowDistance,mode=mode},true));
            start=last=Time.realtimeSinceStartupAsDouble;
            Application.targetFrameRate=mode.StartsWith("profile")?-1:60;
            if(mode.StartsWith("profile"))QualitySettings.vSyncCount=0;
            if(recording)StartCoroutine(Record());
        }
        private void Update()
        {
            double now=Time.realtimeSinceStartupAsDouble;double elapsed=now-start;double dt=Math.Max(0,now-last);last=now;
            weather=mode=="windy"?1:mode=="transition"?Mathf.SmoothStep(0,1,Mathf.Clamp01((float)(elapsed-8)/44)):0;
            float wind=Mathf.Lerp(1,4.2f,weather);
            lower+=new Vector2(5,2)*(float)dt*wind;upper+=new Vector2(11,-3)*(float)dt*Mathf.Lerp(1,3,weather);
            double speed=mode=="calm" && elapsed>30?720:1;clockSeconds+=dt*speed;
            var utc=anchor.AddSeconds(clockSeconds);
            Vector3 sun=SolarDirection(utc,testLatitude,testLongitude);
            // Приближённая отдельная лунная орбита/фаза; не эфемерида и не всегда противоположное солнце.
            double lunar=(utc-new DateTime(2000,1,6,18,14,0,DateTimeKind.Utc)).TotalDays/29.53059*360;
            Vector3 pole=new Vector3(0,(float)Math.Sin(testLatitude*Math.PI/180),(float)Math.Cos(testLatitude*Math.PI/180));
            Vector3 moon=Quaternion.AngleAxis((float)lunar,pole)*sun;
            float day=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.10f,.15f,sun.y));
            sunlight.transform.rotation=Quaternion.LookRotation(-sun,Vector3.up);
            sunlight.intensity=Mathf.Max(0,sun.y)*Mathf.Lerp(1.7f,.75f,weather);
            sunlight.color=Color.Lerp(new Color(1,.57f,.28f),new Color(1,.94f,.82f),Mathf.Clamp01(sun.y*3));
            RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=Color.Lerp(new Color(.008f,.012f,.022f),new Color(.40f,.49f,.59f),day)*Mathf.Lerp(1,.66f,weather);
            RenderSettings.ambientEquatorColor=RenderSettings.ambientSkyColor*.65f;RenderSettings.ambientGroundColor=RenderSettings.ambientSkyColor*.32f;
            RenderSettings.fog=true;RenderSettings.fogMode=FogMode.ExponentialSquared;RenderSettings.fogDensity=Mathf.Lerp(.00016f,.00055f,weather);
            RenderSettings.fogColor=Color.Lerp(new Color(.022f,.028f,.045f),Color.Lerp(new Color(.69f,.76f,.81f),new Color(.64f,.68f,.71f),weather),day);
            RenderSettings.reflectionIntensity=0;
            instance.SetVector("_SunDirection",sun);instance.SetVector("_MoonDirection",moon);instance.SetVector("_Observer",observer.transform.position);
            instance.SetVector("_LowerOffset",new Vector4(lower.x,lower.y,0,0));instance.SetVector("_UpperOffset",new Vector4(upper.x,upper.y,0,0));instance.SetFloat("_Weather",weather);instance.SetFloat("_Evolution",(float)elapsed);
            instance.SetFloat("_CloudsEnabled",clouds?1:0);instance.SetVector("_CelestialPole",pole);instance.SetFloat("_StarRotation",(float)(((utc-new DateTime(2000,1,1,12,0,0,DateTimeKind.Utc)).TotalDays*1.00273790935%1)*2*Math.PI));
            if(mode=="windy" && elapsed>20)
            {
                float t=Mathf.SmoothStep(0,1,Mathf.Clamp01((float)(elapsed-20)/35));
                observer.transform.position=Vector3.Lerp(new Vector3(0,2,0),new Vector3(0,150,-90),t);
            }
            if(recording && elapsed>=nextMetric)
            {
                nextMetric=elapsed+.25;FrameTimingManager.CaptureFrameTimings();uint count=FrameTimingManager.GetLatestTimings(1,timing);
                string line=string.Format(CultureInfo.InvariantCulture,"{0:F3},{1:F3},{2:F3},{3:F3},{4},{5:F4},{6:F5}\n",elapsed,dt*1000,count>0?timing[0].cpuFrameTime:0,count>0?timing[0].gpuFrameTime:0,Profiler.GetTotalAllocatedMemoryLong(),weather,sun.y);
                File.AppendAllText(Path.Combine(output,"metrics.csv"),line);
            }
        }
        private IEnumerator Record()
        {
            double duration=mode.StartsWith("profile")?15:(mode=="shelter" || mode=="air500" || mode=="zenith" || mode=="horizon" || mode=="pilot")?6:mode=="transition"?64:60;
            while(Time.realtimeSinceStartupAsDouble-start<duration)
            {
                yield return new WaitForEndOfFrame();double elapsed=Time.realtimeSinceStartupAsDouble-start;
                if(mode.StartsWith("profile") || elapsed<nextCapture)continue;nextCapture=elapsed+1.0/15;
                string filename="frame-"+(frame++).ToString("D5")+".png";
                ScreenCapture.CaptureScreenshot(Path.Combine(output,filename));
                captures.Add(filename+","+elapsed.ToString("F6",CultureInfo.InvariantCulture));
            }
            File.WriteAllLines(Path.Combine(output,"frames.csv"),captures);File.WriteAllText(Path.Combine(output,"complete.txt"),mode);
            yield return new WaitForSecondsRealtime(1);Application.Quit();
        }
        [Serializable] private sealed class EnvironmentReport {public string device,api,cpu,quality,mode;public int memoryMb,width,height,antiAliasing;public float shadowDistance;}
        private static string Argument(string key){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,key);return i>=0&&i+1<a.Length?a[i+1]:null;}
        private void OnDestroy(){RenderSettings.skybox=previousSky;if(instance!=null)Destroy(instance);}
    }
}
