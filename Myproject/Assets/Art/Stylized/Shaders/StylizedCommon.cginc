// StylizedLit / StylizedLitSpecular 공통 코드.
//
// 목적: 서로 다른 에셋 팩(사실적 메카, 카툰 적, 네온 신전, 원색 소품)을 "같은 세계"처럼 보이게 하는
//       최소한의 공통 규칙 두 가지를 모든 머티리얼에 똑같이 적용한다.
//   1) 채도(_Saturation): 혼자 튀는 원색을 팔레트 안으로 끌어온다.
//   2) 림라이트(_Rim*): 물체 가장자리에 하늘빛 테두리를 더한다. 화풍이 달라도 같은 빛을 받는 것처럼 보이고,
//      배경(초원)과 캐릭터가 구분돼 가독성이 좋아진다.
//
// 속성 이름과 키워드(_NORMALMAP, _EMISSION, _ALPHATEST_ON 등)를 Unity Standard 셰이더와 똑같이 맞췄다.
// 그래서 머티리얼의 셰이더만 바꿔 끼워도 텍스처·값·켜짐 여부가 그대로 유지되고,
// 다시 Standard로 바꾸면 원래 모습으로 돌아간다.

#ifndef STYLIZED_COMMON_INCLUDED
#define STYLIZED_COMMON_INCLUDED

sampler2D _MainTex;
sampler2D _BumpMap;
sampler2D _OcclusionMap;
sampler2D _EmissionMap;
fixed4 _Color;
half _Cutoff;
half _Glossiness;
half _GlossMapScale;
half _BumpScale;
half _OcclusionStrength;
half4 _EmissionColor;

half _Saturation;
half4 _RimColor;
half _RimPower;
half _RimStrength;

struct Input
{
    float2 uv_MainTex;
    float3 viewDir; // o.Normal을 항상 쓰므로 탄젠트 공간 기준 시선 방향
};

// 밝기(휘도)를 유지한 채 채도만 조절한다. 0 = 흑백, 1 = 원본.
inline half3 ApplySaturation(half3 color)
{
    half luma = dot(color, half3(0.299, 0.587, 0.114));
    return lerp(luma.xxx, color, _Saturation);
}

// 시선과 면이 수직에 가까울수록(가장자리) 1에 가까워진다.
// 노멀맵이 아닌 "메시 자체의 면 방향"으로 계산한다. 탄젠트 공간에서 메시 노멀은 (0,0,1)이므로 viewDir.z가 곧 내적이다.
// 노멀맵을 쓰면 돌 균열 같은 잔요철마다 림이 생겨 표면 전체가 서리 낀 것처럼 하얗게 번진다(골렘에서 확인).
inline half3 RimEmission(Input IN)
{
    half facing = saturate(normalize(IN.viewDir).z);
    return _RimColor.rgb * pow(1.0 - facing, _RimPower) * _RimStrength;
}

// 알베도·노멀·AO·발광·잘라내기처럼 Metallic/Specular 두 방식이 공유하는 부분.
// 반환값: 알파(잘라내기 판정 후)
inline half SampleCommon(Input IN, out half3 albedo, out half3 normalTS, out half occlusion, out half3 emission)
{
    fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;

#if defined(_ALPHATEST_ON)
    clip(c.a - _Cutoff); // 신전 머티리얼처럼 Cutout 모드였던 것을 그대로 유지
#endif

    albedo = ApplySaturation(c.rgb);

#if defined(_NORMALMAP)
    normalTS = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);
#else
    normalTS = half3(0, 0, 1);
#endif

    occlusion = lerp(1.0, tex2D(_OcclusionMap, IN.uv_MainTex).g, _OcclusionStrength);

    emission = RimEmission(IN);
#if defined(_EMISSION)
    // 키워드가 꺼진 머티리얼은 Emission 색 값이 남아 있어도 빛나지 않아야 한다(Standard와 동일).
    emission += tex2D(_EmissionMap, IN.uv_MainTex).rgb * _EmissionColor.rgb;
#endif

    return c.a;
}

#endif
