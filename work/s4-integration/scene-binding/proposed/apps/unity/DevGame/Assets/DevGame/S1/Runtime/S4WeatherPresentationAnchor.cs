using UnityEngine;

namespace DevGame.S1
{
    // Только клиентская картинка/звук вокруг фактической owner camera. Никаких
    // raycasts, shelter inference, server clocks, повреждений или изменения тела.
    [DefaultExecutionOrder(900),DisallowMultipleComponent]
    public sealed class S4WeatherPresentationAnchor : MonoBehaviour
    {
        public S1Game Game;
        public Transform EmitterRoot;
        public S4ClimatePresentation Climate;
        public AudioSource Thunder;
        bool lightningWasVisible;
        void LateUpdate()
        {
            var player=Game!=null?Game.LocalPlayer:null;
            var lifecycle=Game!=null?Game.GetComponent<S4WorldClientLifecycle>():null;
            var projection=Game!=null?Game.GetComponent<S4ZoneClient>():null;
            var camera=player!=null&&player.IsOwner?player.GetComponentInChildren<Camera>():null;
            bool visible=Game!=null&&!Game.IsDedicated&&Game.S4WorldProfile&&camera!=null&&Climate!=null&&EmitterRoot!=null&&
                lifecycle!=null&&lifecycle.CurrentSpace==S4InterestIndex.Surface&&player.S4WorldSpace.Value.ToString()==lifecycle.CurrentSpace&&
                projection!=null&&projection.WeatherGeometryReady&&!projection.WeatherCovered;
            if(visible)
            {
                Vector3 next=camera.transform.position+Vector3.up*8;
                if((next-EmitterRoot.position).sqrMagnitude>900){Climate.Rain?.Clear(true);Climate.Snow?.Clear(true);}
                EmitterRoot.position=next;
            }
            Present(Climate!=null?Climate.Rain:null,visible);Present(Climate!=null?Climate.Snow:null,visible);
            Audio(Climate!=null?Climate.RainLoop:null,visible);Audio(Climate!=null?Climate.WindLoop:null,visible);
            bool lightning=visible&&Climate.Lightning!=null&&Climate.Lightning.enabled;
            if(Thunder!=null){Thunder.mute=!visible;if(!visible&&Thunder.isPlaying)Thunder.Stop();else if(lightning&&!lightningWasVisible&&Thunder.clip!=null)Thunder.PlayOneShot(Thunder.clip,.75f);}
            lightningWasVisible=lightning;
        }
        static void Present(ParticleSystem value,bool visible)
        {
            if(value==null)return;
            var emission=value.emission;emission.enabled=visible;
            var renderer=value.GetComponent<ParticleSystemRenderer>();if(renderer!=null)renderer.enabled=visible;
            if(!visible&&value.isPlaying)value.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        static void Audio(AudioSource value,bool visible){if(value==null)return;value.mute=!visible;if(!visible&&value.isPlaying)value.Stop();}
        void OnDisable(){Present(Climate!=null?Climate.Rain:null,false);Present(Climate!=null?Climate.Snow:null,false);Audio(Climate!=null?Climate.RainLoop:null,false);Audio(Climate!=null?Climate.WindLoop:null,false);if(Thunder!=null)Thunder.Stop();}
    }
}
