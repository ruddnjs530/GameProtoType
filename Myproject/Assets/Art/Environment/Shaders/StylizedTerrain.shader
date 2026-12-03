// 로우폴리 지형·바위용 스타일라이즈드 셰이더 (Built-in 렌더 파이프라인, Surface Shader).
//
// 왜 필요한가:
//   기존 지형 머티리얼은 64x64 팔레트 텍스처 + 단색 틴트라서 넓은 면이 한 가지 색으로 칠해졌다.
//   로우폴리가 "싸 보이는" 가장 큰 원인이 이 단조로움이다.
//   이 셰이더는 UV를 쓰지 않고 "월드 좌표"와 "면의 방향(노멀)"으로 색을 정한다.
//     1) 위를 보는 면(평지) = 풀, 옆을 보는 면(절벽) = 암석   → 경사 마스크
//     2) 넓은 노이즈로 풀색 얼룩, 높이에 따른 암석 지층 무늬 → 단색 면 해소
//     3) 낮은 곳은 약간 어둡게                           → 지형 높낮이가 읽힘
//   UV가 필요 없으므로 에셋을 바꿔도, 랜덤 맵 모듈을 이어 붙여도 이음새 없이 같은 질감이 나온다.
//
// 조명/그림자/Fog는 Surface Shader가 Standard 조명 모델로 자동 처리한다.
Shader "Custom/Environment/StylizedTerrain"
{
    Properties
    {
        [Header(Grass  top faces)]
        _GrassColorA ("풀 색 A", Color) = (0.38, 0.52, 0.22, 1)
        _GrassColorB ("풀 색 B (얼룩)", Color) = (0.55, 0.60, 0.28, 1)
        _GrassNoiseScale ("풀 얼룩 크기 (작을수록 큼)", Float) = 0.035
        _GrassDetailScale ("풀 잔무늬 크기", Float) = 0.35
        _GrassDetailStrength ("풀 잔무늬 세기", Range(0, 0.5)) = 0.12

        [Header(Rock  side faces)]
        _RockColorA ("암석 색 A", Color) = (0.45, 0.42, 0.38, 1)
        _RockColorB ("암석 색 B (지층)", Color) = (0.34, 0.33, 0.32, 1)
        _StrataScale ("지층 간격 (클수록 촘촘)", Float) = 0.45
        _RockNoiseScale ("암석 노이즈 크기", Float) = 0.15
        _StrataWarp ("지층 휘어짐 (클수록 불규칙)", Range(0, 12)) = 6

        [Header(Slope blend)]
        _SlopeMin ("풀이 시작되는 기울기 (normal.y)", Range(0, 1)) = 0.60
        _SlopeMax ("완전히 풀이 되는 기울기 (normal.y)", Range(0, 1)) = 0.80
        _SlopeNoise ("경계 불규칙함", Range(0, 0.5)) = 0.15

        [Header(Height tint)]
        _LowTint ("낮은 곳 색 곱", Color) = (0.80, 0.85, 0.82, 1)
        _HeightMin ("어두워지는 높이 (월드 Y)", Float) = -2
        _HeightMax ("원래 색이 되는 높이 (월드 Y)", Float) = 8

        [Header(Surface)]
        _Smoothness ("매끄러움", Range(0, 1)) = 0.08
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200

        CGPROGRAM
        // Standard: 기존 Standard 머티리얼과 같은 조명 반응. fullforwardshadows: 포인트/스팟 라이트 그림자도 받음.
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        fixed4 _GrassColorA, _GrassColorB, _RockColorA, _RockColorB, _LowTint;
        float _GrassNoiseScale, _GrassDetailScale, _GrassDetailStrength;
        float _StrataScale, _RockNoiseScale, _StrataWarp;
        float _SlopeMin, _SlopeMax, _SlopeNoise;
        float _HeightMin, _HeightMax, _Smoothness;

        struct Input
        {
            float3 worldPos;     // 픽셀의 월드 좌표 (Unity가 자동으로 채움)
            float3 worldNormal;  // 픽셀의 월드 노멀 (o.Normal을 쓰지 않으므로 그대로 사용 가능)
        };

        // ---- 노이즈: 텍스처 없이 수학으로 만드는 얼룩 무늬 ----
        float hash21(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        // Value noise: 격자 꼭짓점마다 랜덤 값을 두고 부드럽게 보간한다.
        float valueNoise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            float2 u = f * f * (3 - 2 * f); // smoothstep 곡선: 격자 경계가 각져 보이지 않게
            float a = hash21(i);
            float b = hash21(i + float2(1, 0));
            float c = hash21(i + float2(0, 1));
            float d = hash21(i + float2(1, 1));
            return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
        }

        // 여러 크기의 노이즈를 겹쳐(fBm) 자연스러운 얼룩을 만든다.
        float fbm(float2 p)
        {
            float v = 0, amp = 0.5;
            for (int k = 0; k < 3; k++) { v += valueNoise(p) * amp; p *= 2.03; amp *= 0.5; }
            return v / 0.875;
        }

        // 트라이플래너: X/Y/Z 세 방향에서 노이즈를 투영하고 면 방향으로 섞는다.
        // UV 없이도 절벽 옆면에 늘어지지 않은 무늬를 입히기 위함.
        float triplanarNoise(float3 pos, float3 n, float scale)
        {
            float3 w = abs(n);
            w = w / (w.x + w.y + w.z);
            return valueNoise(pos.zy * scale) * w.x
                 + valueNoise(pos.xz * scale) * w.y
                 + valueNoise(pos.xy * scale) * w.z;
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float3 n = normalize(IN.worldNormal);
            float3 p = IN.worldPos;

            // 1) 풀 색: 큰 얼룩(A↔B) + 작은 잔무늬(밝기 변화)
            float big = fbm(p.xz * _GrassNoiseScale);
            float3 grass = lerp(_GrassColorA.rgb, _GrassColorB.rgb, smoothstep(0.35, 0.65, big));
            float detail = valueNoise(p.xz * _GrassDetailScale);
            grass *= 1 + (detail - 0.5) * 2 * _GrassDetailStrength;

            // 2) 암석 색: 높이(Y)에 따라 반복되는 지층 + 트라이플래너 노이즈로 지층선을 흔든다
            float rockN = triplanarNoise(p, n, _RockNoiseScale);
            // 지층선이 자로 그은 듯 평행하면 "케이크 단면"처럼 보이므로,
            // 큰 노이즈(rockBig)로 높이를 크게 흔들고 두 번째 sin으로 줄 굵기를 불규칙하게 만든다.
            float rockBig = triplanarNoise(p, n, _RockNoiseScale * 0.25);
            float sy = (p.y + (rockN + rockBig) * _StrataWarp) * _StrataScale * 6.2831;
            float strata = (sin(sy) + sin(sy * 0.37 + 1.7)) * 0.25 + 0.5;
            float3 rock = lerp(_RockColorA.rgb, _RockColorB.rgb, smoothstep(0.25, 0.75, strata));
            rock *= 0.9 + rockN * 0.2;

            // 3) 경사 마스크: normal.y가 클수록(위를 볼수록) 풀. 노이즈로 경계를 불규칙하게.
            float slope = n.y + (big - 0.5) * 2 * _SlopeNoise;
            float grassMask = smoothstep(_SlopeMin, _SlopeMax, slope);
            float3 col = lerp(rock, grass, grassMask);

            // 4) 높이 틴트: 낮은 곳을 살짝 어둡고 차갑게 → 골짜기와 언덕이 구분됨
            float h = saturate((p.y - _HeightMin) / max(0.001, _HeightMax - _HeightMin));
            col *= lerp(_LowTint.rgb, 1, h);

            o.Albedo = col;
            o.Metallic = 0;
            o.Smoothness = _Smoothness;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
