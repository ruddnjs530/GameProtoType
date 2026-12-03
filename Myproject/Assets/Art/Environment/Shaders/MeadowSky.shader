// 안개 낀 초원용 그라데이션 하늘.
// 왜 직접 만드나: 기본 Procedural Skybox는 지평선 색을 Fog 색과 맞출 방법이 없어서
// 멀리 있는 산이 하늘에 녹아들지 않고 경계선이 생긴다. 이 셰이더는 지평선/아래쪽 색을
// RenderSettings.fogColor와 같은 값으로 두어 "산 → 안개 → 하늘"이 끊김 없이 이어지게 한다.
Shader "Custom/Environment/MeadowSky"
{
    Properties
    {
        _TopColor ("하늘 위쪽 색", Color) = (0.36, 0.56, 0.78, 1)
        _HorizonColor ("지평선 색 (Fog 색과 맞춤)", Color) = (0.70, 0.80, 0.80, 1)
        _BottomColor ("지평선 아래 색 (Fog 색과 맞춤)", Color) = (0.70, 0.80, 0.80, 1)
        _HorizonSharpness ("지평선 퍼짐 (작을수록 넓게 퍼짐)", Range(0.5, 8)) = 2.2
        _HorizonOffset ("지평선 높이 보정", Range(-0.3, 0.3)) = 0.02

        _SunColor ("태양 색", Color) = (1, 0.92, 0.78, 1)
        _SunSize ("태양 원반 크기", Range(0.0001, 0.02)) = 0.0025
        _SunGlowPower ("태양 주변 빛 번짐 범위 (작을수록 넓음)", Range(1, 64)) = 6
        _SunGlowIntensity ("태양 주변 빛 세기", Range(0, 2)) = 0.45
    }
    SubShader
    {
        // Background 큐 + 깊이 쓰기 끔: 스카이박스 표준 설정
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            fixed4 _TopColor, _HorizonColor, _BottomColor, _SunColor;
            float _HorizonSharpness, _HorizonOffset;
            float _SunSize, _SunGlowPower, _SunGlowIntensity;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                // 스카이박스 메시의 정점 위치 = 바라보는 방향
                o.dir = v.vertex.xyz;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 dir = normalize(i.dir);
                float y = dir.y - _HorizonOffset;

                // 위쪽: 지평선색 → 위쪽색. pow로 지평선 근처를 넓게 남겨 "뿌연" 느낌을 만든다.
                float up = saturate(y);
                float tUp = 1 - pow(1 - up, _HorizonSharpness);
                float3 sky = lerp(_HorizonColor.rgb, _TopColor.rgb, tUp);

                // 아래쪽: 지평선색 → 아래색. 맵 가장자리 아래로 보이는 빈 공간이 안개처럼 보이게 한다.
                float down = saturate(-y * 4);
                sky = lerp(sky, _BottomColor.rgb, down);

                // 태양: 씬의 Directional Light 방향(_WorldSpaceLightPos0)을 그대로 사용해서
                // 라이트를 돌리면 하늘의 태양 위치도 같이 움직인다.
                float3 sunDir = normalize(_WorldSpaceLightPos0.xyz);
                float sunDot = saturate(dot(dir, sunDir));
                float glow = pow(sunDot, _SunGlowPower) * _SunGlowIntensity;
                float disc = smoothstep(1 - _SunSize, 1 - _SunSize * 0.5, sunDot);
                sky += _SunColor.rgb * (glow + disc * 2);

                return fixed4(sky, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
