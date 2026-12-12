// Proposed source asset. Unity compile/render has not been run in this scope.
// Runtime adapter uses the authored +Z barrel axis; WeaponRoot origin is below the bore.
// Dot follows an infinite world direction through the physical lens window.
Shader "DevGame/RealismSample/Optic1xReticle"
{
    Properties
    {
        _GlassColor ("Glass tint", Color) = (0.07, 0.18, 0.20, 0.07)
        [HDR] _ReticleColor ("Reticle", Color) = (5, 0.025, 0.01, 1)
        _AngularRadius ("Dot angular radius radians", Float) = 0.00058
        _OpticForwardWS ("Optic forward world direction", Vector) = (0,0,1,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 vertex : SV_POSITION; float3 world : TEXCOORD0; };
            float4 _GlassColor, _ReticleColor, _OpticForwardWS;
            float _AngularRadius;
            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float3 ray = normalize(i.world - _WorldSpaceCameraPos);
                float3 axis = normalize(_OpticForwardWS.xyz);
                float radial = length(cross(ray, axis));
                float aa = max(fwidth(radial), 0.000025);
                float dotAlpha = (1 - smoothstep(_AngularRadius-aa, _AngularRadius+aa, radial)) * step(0, dot(ray, axis));
                float halo = (1 - smoothstep(_AngularRadius, _AngularRadius*2.6+aa, radial)) * 0.12 * step(0, dot(ray, axis));
                float a = max(_GlassColor.a, saturate(dotAlpha + halo));
                return float4(lerp(_GlassColor.rgb, _ReticleColor.rgb, saturate(dotAlpha+halo)), a);
            }
            ENDCG
        }
    }
}
