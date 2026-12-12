Shader "DevGame/VisualSlice/SettlementSky"
{
    Properties
    {
        _Zenith ("Небо", Color) = (.20,.32,.44,1)
        _Horizon ("Горизонт", Color) = (.68,.72,.70,1)
        _Cloud ("Облака", Color) = (.86,.85,.79,1)
        _CloudOffset ("Смещение облаков", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Zenith, _Horizon, _Cloud, _CloudOffset;
            struct input { float4 vertex : POSITION; };
            struct vary { float4 vertex : SV_POSITION; float3 direction : TEXCOORD0; };
            vary vert(input v) { vary o; o.vertex = UnityObjectToClipPos(v.vertex); o.direction = v.vertex.xyz; return o; }
            float hash(float2 p) { return frac(sin(dot(p, float2(127.1,311.7))) * 43758.5453); }
            float noise(float2 p)
            {
                float2 i=floor(p), f=frac(p); f=f*f*(3-2*f);
                return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
            }
            fixed4 frag(vary i) : SV_Target
            {
                float3 d=normalize(i.direction);
                float up=saturate(d.y);
                float3 sky=lerp(_Horizon.rgb,_Zenith.rgb,pow(up,.45));
                float2 uv=d.xz/max(.04,d.y)*1.7+_CloudOffset.xy;
                float n=0, weight=.5;
                for(int octave=0;octave<5;octave++) { n+=noise(uv)*weight; uv=uv*2.03+11.7; weight*=.5; }
                float coverage=smoothstep(.43,.69,n)*smoothstep(.08,.28,up);
                float3 cloud=lerp(_Cloud.rgb*.67,_Cloud.rgb,smoothstep(.46,.75,n));
                sky=lerp(sky,cloud,coverage*.92);
                float sun=saturate(dot(d,normalize(float3(.47,.56,-.68))));
                sky+=float3(1,.86,.60)*pow(sun,350)*.65*(1-coverage);
                return float4(sky,1);
            }
            ENDCG
        }
    }
}
