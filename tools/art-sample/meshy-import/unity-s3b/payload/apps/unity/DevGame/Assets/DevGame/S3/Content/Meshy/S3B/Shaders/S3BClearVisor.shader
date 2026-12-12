Shader "DevGame/Meshy/S3BClearVisor"
{
    Properties
    {
        _Color ("Glass tint", Color) = (.32,.42,.45,.12)
        _Metallic ("Metallic", Range(0,1)) = 0
        _Glossiness ("Smoothness", Range(0,1)) = .925
        [HideInInspector] _Mode ("Mode", Float) = 3
        [HideInInspector] _SrcBlend ("Source blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination blend", Float) = 10
        [HideInInspector] _ZWrite ("Z write", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off
        ZWrite [_ZWrite]
        Blend [_SrcBlend] [_DstBlend]
        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Standard alpha:premul keepalpha
        fixed4 _Color; half _Metallic, _Glossiness;
        struct Input { float facing : VFACE; };
        void surf(Input i, inout SurfaceOutputStandard o)
        {
            o.Albedo=_Color.rgb; o.Metallic=_Metallic; o.Smoothness=_Glossiness;
            o.Alpha=_Color.a; o.Normal=float3(0,0,i.facing>=0?1:-1);
        }
        ENDCG
    }
    FallBack "Transparent/VertexLit"
}
