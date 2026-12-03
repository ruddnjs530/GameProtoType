// Standard(Metallic setup) 대체용. 공통 규칙(채도·림라이트)은 StylizedCommon.cginc 참고.
Shader "Custom/Stylized/Lit"
{
    Properties
    {
        // ---- Standard와 같은 이름: 셰이더만 바꿔도 값이 유지된다 ----
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.5
        _Glossiness ("Smoothness", Range(0,1)) = 0.5
        _GlossMapScale ("Smoothness Scale", Range(0,1)) = 1
        [Gamma] _Metallic ("Metallic", Range(0,1)) = 0
        _MetallicGlossMap ("Metallic (R) Smoothness (A)", 2D) = "white" {}
        _BumpScale ("Normal Scale", Float) = 1
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _OcclusionStrength ("Occlusion Strength", Range(0,1)) = 1
        _OcclusionMap ("Occlusion", 2D) = "white" {}
        [HDR] _EmissionColor ("Emission Color", Color) = (0,0,0,1)
        _EmissionMap ("Emission", 2D) = "white" {}

        // ---- 화풍 통일용 ----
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
        // addshadow: 잘라내기(clip)가 그림자에도 반영되도록 그림자 패스를 surf로 생성
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0
        #pragma shader_feature _NORMALMAP
        #pragma shader_feature _EMISSION
        #pragma shader_feature _METALLICGLOSSMAP
        #pragma shader_feature _ALPHATEST_ON
        #include "StylizedCommon.cginc"

        sampler2D _MetallicGlossMap;
        half _Metallic;

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            half3 albedo, normalTS, emission; half occlusion;
            o.Alpha = SampleCommon(IN, albedo, normalTS, occlusion, emission);
            o.Albedo = albedo;
            o.Normal = normalTS;
            o.Occlusion = occlusion;
            o.Emission = emission;

        #if defined(_METALLICGLOSSMAP)
            half4 mg = tex2D(_MetallicGlossMap, IN.uv_MainTex);
            o.Metallic = mg.r;
            o.Smoothness = mg.a * _GlossMapScale;
        #else
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
        #endif
        }
        ENDCG
    }
    FallBack "Standard"
}
