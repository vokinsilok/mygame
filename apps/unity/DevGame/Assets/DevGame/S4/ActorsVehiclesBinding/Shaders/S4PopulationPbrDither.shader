Shader "DevGame/S4/Population PBR Dither"
{
    Properties
    {
        _Color ("Base colour", Color) = (1,1,1,1)
        _MainTex ("Base colour sRGB", 2D) = "white" {}
        [Normal] _BumpMap ("Tangent normal", 2D) = "bump" {}
        _BumpScale ("Normal strength", Range(0,2)) = 0.65
        _MetallicGlossMap ("R metallic / A smoothness", 2D) = "white" {}
        _Metallic ("Metallic multiplier", Range(0,1)) = 1
        _Glossiness ("Smoothness multiplier", Range(0,1)) = 1
        _PopulationOpacity ("Population opacity", Range(0,1)) = 1
        _SurfaceAlpha ("Authored surface alpha", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        LOD 300
        Cull Off
        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Standard fullforwardshadows addshadow keepalpha
        #include "UnityStandardUtils.cginc"
        sampler2D _MainTex, _BumpMap, _MetallicGlossMap;
        fixed4 _Color;
        half _BumpScale, _Metallic, _Glossiness, _PopulationOpacity, _SurfaceAlpha;
        struct Input { float2 uv_MainTex; float3 worldPos; };
        half Bayer4(float2 pixel)
        {
            int x = (int)(frac(floor(pixel.x)*0.25)*4.0);
            int y = (int)(frac(floor(pixel.y)*0.25)*4.0);
            // Один и тот же cutout используется surface и автоматически созданной shadow pass.
            if (y==0) return (x==0?0:x==1?8:x==2?2:10)/16.0h + 0.03125h;
            if (y==1) return (x==0?12:x==1?4:x==2?14:6)/16.0h + 0.03125h;
            if (y==2) return (x==0?3:x==1?11:x==2?1:9)/16.0h + 0.03125h;
            return (x==0?15:x==1?7:x==2?13:5)/16.0h + 0.03125h;
        }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            // worldPos доступен также в generated shadow caster; нет зависимости
            // от screenPos текущей камеры или размера shadow-map.
            float2 pixel = (IN.worldPos.xz + IN.worldPos.yy * float2(0.477,0.263)) * 256.0;
            clip(saturate(_PopulationOpacity * _SurfaceAlpha * c.a) - Bayer4(pixel));
            fixed4 packed = tex2D(_MetallicGlossMap, IN.uv_MainTex);
            o.Albedo = c.rgb;
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);
            o.Metallic = saturate(packed.r * _Metallic);
            o.Smoothness = saturate(packed.a * _Glossiness);
            o.Occlusion = 1;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack Off
}
