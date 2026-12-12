using System;

namespace DevGame.V01.Presentation
{
    /// <summary>Параметры принятых клипов; эта политика не перемещает игровой root.</summary>
    public readonly struct ForwardBlendConfiguration
    {
        public readonly float JogSpeed, RunSpeed, JogSeconds, RunSeconds, IdleSeconds;
        public ForwardBlendConfiguration(float jogSpeed, float runSpeed, float jogSeconds, float runSeconds, float idleSeconds)
        { JogSpeed=jogSpeed; RunSpeed=runSpeed; JogSeconds=jogSeconds; RunSeconds=runSeconds; IdleSeconds=idleSeconds; }
        public bool Valid=>Finite(JogSpeed)&&Finite(RunSpeed)&&Finite(JogSeconds)&&Finite(RunSeconds)&&Finite(IdleSeconds)
            && JogSpeed>0 && RunSpeed>JogSpeed && JogSeconds>0 && RunSeconds>0 && IdleSeconds>0;
        internal static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
    }

    public readonly struct ForwardBlendFrame
    {
        public readonly PresentationMode Mode;
        public readonly float Speed, IdleWeight, JogWeight, RunWeight, Phase, Rate, JogRate, RunRate;
        public ForwardBlendFrame(PresentationMode mode, float speed, float idle, float jog, float run, float phase, float rate, float jogRate=0, float runRate=0)
        { Mode=mode; Speed=speed; IdleWeight=idle; JogWeight=jog; RunWeight=run; Phase=phase; Rate=rate; JogRate=jogRate; RunRate=runRate; }
    }

    /// <summary>Непрерывные веса и общий clock. Контакт blended skin требует отдельной проверки в Unity.</summary>
    public sealed class ForwardBlendPolicy
    {
        private const float NoiseSpeed=.001f, EnterSpeed=.04f, ExitSpeed=.02f, StopHoldSeconds=.08f;
        private float stillSeconds, phase;
        public bool Moving {get;private set;}
        public void Reset(){Moving=false; stillSeconds=0; phase=0;}
        public ForwardBlendFrame Step(float rawSpeed, float filteredSpeed, float forwardDot, float dt,
            bool ready, bool discontinuity, ForwardBlendConfiguration config)
        {
            if(!ready){Reset(); return Empty(PresentationMode.Hidden);}
            if(!config.Valid || !ForwardBlendConfiguration.Finite(rawSpeed) || !ForwardBlendConfiguration.Finite(filteredSpeed)
                || !ForwardBlendConfiguration.Finite(forwardDot) || !ForwardBlendConfiguration.Finite(dt)
                || rawSpeed<0 || filteredSpeed<0 || dt<=0 || dt>.25f || discontinuity
                || filteredSpeed>config.RunSpeed*1.1f || (filteredSpeed>NoiseSpeed && forwardDot<.94f))
            { Reset(); return Empty(PresentationMode.Unsupported); }
            if(rawSpeed>=EnterSpeed)Moving=true;
            stillSeconds=rawSpeed<=ExitSpeed?stillSeconds+dt:0;
            if(stillSeconds>=StopHoldSeconds)Moving=false;
            // Ненулевое реальное перемещение не получает чистый Idle даже ниже порога hysteresis.
            float speed=rawSpeed<=NoiseSpeed && !Moving && stillSeconds>=StopHoldSeconds?0:filteredSpeed;
            if(rawSpeed>NoiseSpeed && speed<=NoiseSpeed)speed=Math.Min(rawSpeed,config.RunSpeed*1.1f);
            float idle=0,jog,run=0;
            if(speed<=config.JogSpeed){jog=speed/config.JogSpeed; idle=1-jog;}
            else {run=Math.Min(1,(speed-config.JogSpeed)/(config.RunSpeed-config.JogSpeed)); jog=1-run;}
            float gait=jog+run;
            float rate=speed>config.RunSpeed?Math.Min(1.1f,speed/config.RunSpeed):1;
            // Низкая скорость меняет амплитуду через веса, а не растягивает Jog в длинный цикл.
            float frequency=gait>0?(jog/config.JogSeconds+run/config.RunSeconds)/gait:1/config.IdleSeconds;
            frequency*=rate;
            if(jog>0 && run>0)
            {
                // Общая частота обоих активных gait ограничена пересечением их диапазонов ±10%.
                float minimum=Math.Max(.9f/config.JogSeconds,.9f/config.RunSeconds);
                float maximum=Math.Min(1.1f/config.JogSeconds,1.1f/config.RunSeconds);
                if(minimum>maximum){Reset();return Empty(PresentationMode.Unsupported);}
                frequency=Math.Max(minimum,Math.Min(maximum,frequency));
            }
            float jogRate=jog>0?frequency*config.JogSeconds:0,runRate=run>0?frequency*config.RunSeconds:0;
            rate=jog>=run && jog>0?jogRate:run>0?runRate:1;
            phase+=dt*frequency; phase-=(float)Math.Floor(phase);
            return new ForwardBlendFrame(speed==0?PresentationMode.Idle:PresentationMode.ForwardBlend,speed,idle,jog,run,phase,rate,jogRate,runRate);
        }
        private ForwardBlendFrame Empty(PresentationMode mode)=>new ForwardBlendFrame(mode,0,0,0,0,phase,1);
    }
}
