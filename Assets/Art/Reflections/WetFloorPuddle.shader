// 젖은 바닥 · 물웅덩이 반사 (MFS). WetFloorReflectionCamera가 찍은 거울 그림(_WetFloorReflectionTex)을 화면 자리 그대로 위아래 뒤집어 읽는다.
//  · 거울: 반사 카메라가 메인 카메라를 바닥 기준으로 뒤집어 따라가므로 발끝이 붙고, 시점 · 원근 · 배경 깊이감이 맞는다
//  · 물: 일렁임(물결), 바닥에서 멀수록 흐려지고(_BlurDistance) 옅어짐(_FadeDistance), 물 색 · 어두워짐, 가장자리 부드럽게
// 스프라이트의 알파가 웅덩이 모양이다
Shader "MFS/Wet Floor Puddle"
{
    Properties
    {
        [PerRendererData] _MainTex ("웅덩이 모양 (스프라이트 알파)", 2D) = "white" {}
        _Strength ("반사 세기", Range(0, 1)) = 0.9
        _EdgeSoftness ("가장자리 부드럽게", Range(0.01, 1)) = 0.5
        _WaterTint ("물 색", Color) = (0.62, 0.72, 0.88, 1)
        _TintAmount ("물 색 섞기", Range(0, 1)) = 0.25
        _Darken ("어둡게", Range(0, 1)) = 0.2
        _FadeDistance ("옅어지는 거리 (칸, 바닥에서)", Float) = 2.5
        _BlurDistance ("흐려지는 거리 (칸, 바닥에서)", Float) = 2
        _BlurMax ("최대 흐림 (화면 비율)", Range(0, 0.02)) = 0.004
        _RippleStrength ("물결 세기 (화면 비율)", Range(0, 0.02)) = 0.0015
        _RippleScale ("물결 촘촘함", Float) = 2
        _RippleSpeed ("물결 빠르기", Float) = 0.9
        [Toggle] _FlipY ("위아래 뒤집기 (반사가 거꾸로면 끄기)", Float) = 1
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);
        TEXTURE2D(_WetFloorReflectionTex);
        SAMPLER(sampler_WetFloorReflectionTex);
        float _WetFloorPlaneY;

        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            float _Strength;
            float _EdgeSoftness;
            float4 _WaterTint;
            float _TintAmount;
            float _Darken;
            float _FadeDistance;
            float _BlurDistance;
            float _BlurMax;
            float _RippleStrength;
            float _RippleScale;
            float _RippleSpeed;
            float _FlipY;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float2 uv : TEXCOORD0;
            float4 color : COLOR;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            float4 color : COLOR;
            float4 screenPos : TEXCOORD1;
            float3 positionWS : TEXCOORD2;
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
            output.positionCS = position.positionCS;
            output.positionWS = position.positionWS;
            output.screenPos = ComputeScreenPos(position.positionCS);
            output.uv = TRANSFORM_TEX(input.uv, _MainTex);
            output.color = input.color;
            return output;
        }

        //흐림 샘플 자리 (세로로 길게 — 물에 비친 것은 세로로 번진다)
        static const float2 BlurTaps[9] =
        {
            float2(0, 0), float2(0.5, 0.35), float2(-0.5, 0.35), float2(0.5, -0.35), float2(-0.5, -0.35),
            float2(0, 0.8), float2(0, -0.8), float2(0.25, 1), float2(-0.25, -1)
        };

        half4 Frag(Varyings input) : SV_Target
        {
            //웅덩이 모양 (가장자리 부드럽게)
            float shape = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).a * input.color.a;
            float mask = smoothstep(0.0, _EdgeSoftness, shape);
            clip(mask - 0.001);

            //바닥(반사면)에서 얼마나 떨어졌는지 — 멀수록 흐리고 옅다
            float depth = abs(_WetFloorPlaneY - input.positionWS.y);
            float blurK = saturate(depth / max(0.01, _BlurDistance));
            float fade = saturate(1.0 - depth / max(0.01, _FadeDistance));

            //거울 자리: 내 화면 자리를 위아래 뒤집는다
            float2 uv = input.screenPos.xy / input.screenPos.w;
            if (_FlipY > 0.5) uv.y = 1.0 - uv.y;

            //물결: 두 겹의 사인파로 일렁인다. 바닥에서 멀수록 더 크게
            float t = _Time.y * _RippleSpeed;
            float2 w = input.positionWS.xy * _RippleScale;
            float rippleX = sin(w.x * 1.7 + t * 2.1 + sin(w.y * 3.1 + t) * 0.8) + 0.6 * sin(w.x * 3.9 - t * 1.3 + w.y * 2.3);
            float rippleY = cos(w.x * 2.3 - t * 1.7 + w.y * 4.0);
            uv += float2(rippleX, rippleY * 0.5) * _RippleStrength * (0.35 + 0.65 * blurK);

            //흐림
            float blur = _BlurMax * blurK;
            half3 color = 0;
            [unroll] for (int i = 0; i < 9; i++)
                color += SAMPLE_TEXTURE2D(_WetFloorReflectionTex, sampler_WetFloorReflectionTex, uv + BlurTaps[i] * blur).rgb;
            color /= 9.0;

            //물: 조금 어둡게, 물 색을 섞는다
            color *= (1.0 - _Darken);
            half luminance = dot(color, half3(0.299, 0.587, 0.114));
            color = lerp(color, _WaterTint.rgb * luminance * 1.4, _TintAmount);

            float alpha = saturate(mask * _Strength * fade);
            return half4(color, alpha);
        }
        ENDHLSL

        Pass
        {
            Name "Universal2D"
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }
}
