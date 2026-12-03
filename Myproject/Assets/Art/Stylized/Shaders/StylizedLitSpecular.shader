// Standard (Specular setup) 대체용. 플레이어 메카(HP)와 총(GunTwoBlack)이 이 방식이다.
// 공통 규칙(채도·림라이트)은 StylizedCommon.cginc 참고.
Shader "Custom/Stylized/Lit (Specular)"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.5
        _Glossiness ("Smoothness", Range(0,1)) = 0.5
        _GlossMapScale ("Smoothness Scale", Range(0,1)) = 1
        _SpecColor ("Specular", Color) = (0.2,0.2,0.2,1)
        _SpecGlossMap ("Specular (RGB) Smoothness (A)", 2D) = "white" {}
        _BumpScale ("Normal Scale", Float) = 1
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _OcclusionStrength ("Occlusion Strength", Range(0,1)) = 1
        _OcclusionMap ("Occlusion", 2D) = "white" {}
        [HDR] _EmissionColor ("Emission Color", Color) = (0,0,0,1)
        _EmissionMap ("Emission", 2D) = "white" {}

        [Header(Stylize)]
        _Saturation ("채도 (1 = 원본)", Range(0, 1.5)) = 1
        _RimColor ("림라이트 색", Color) = (0.80, 0.90, 0.95, 1)
        _RimPower ("림라이트 두께 (클수록 얇음)", Range(0.5, 8)) = 3
        _RimStrength ("림라이트 세기", Range(0, 1)) = 0.3
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300

        CGPROGRAM
        #pragma surface surf StandardSpecular fullforwardshadows addshadow
        #pragma target 3.0
        #pragma shader_feature _NORMALMAP
        #pragma shader_feature _EMISSION
        #pragma shader_feature _SPECGLOSSMAP
        #pragma shader_feature _ALPHATEST_ON
        #include "StylizedCommon.cginc"

        sampler2D _SpecGlossMap;
        // _SpecColor는 Unity 조명 include(UnityLightingCommon)에 이미 선언돼 있어 다시 선언하지 않는다.

        void surf (Input IN, inout SurfaceOutputStandardSpecular o)
        {
            half3 albedo, normalTS, emission; half occlusion;
            o.Alpha = SampleCommon(IN, albedo, normalTS, occlusion, emission);
            o.Albedo = albedo;
            o.Normal = normalTS;
            o.Occlusion = occlusion;
            o.Emission = emission;

        #if defined(_SPECGLOSSMAP)
            half4 sg = tex2D(_SpecGlossMap, IN.uv_MainTex);
            o.Specular = sg.rgb;
            o.Smoothness = sg.a * _GlossMapScale;
        #else
            o.Specular = _SpecColor.rgb;
            o.Smoothness = _Glossiness;
        #endif
        }
        ENDCG
    }
    FallBack "Standard (Specular setup)"
}
