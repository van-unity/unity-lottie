Shader "BabyCheese/Lottie/Unlit"
{
    Properties
    {
        _Opacity("Opacity", Range(0, 1)) = 1
        _MainTex("Texture", 2D) = "white" {}
        [HideInInspector] _UseTexture("Use Texture", Float) = 0
        [HideInInspector] _LottieFrame("Lottie Frame", Float) = 0
        [HideInInspector] _LottieUseFrameSelection("Use Lottie Frame Selection", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "LottieUnlit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            Cull Off
            ZWrite Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma instancing_options forcemaxcount:16

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Opacity;
                half _UseTexture;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(LottiePerInstance)
                UNITY_DEFINE_INSTANCED_PROP(float, _LottieFrame)
                UNITY_DEFINE_INSTANCED_PROP(float, _LottieUseFrameSelection)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow0_0)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow1_0)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerStyle_0)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow0_1)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow1_1)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerStyle_1)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow0_2)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow1_2)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerStyle_2)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow0_3)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow1_3)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerStyle_3)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow0_4)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow1_4)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerStyle_4)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow0_5)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow1_5)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerStyle_5)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow0_6)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow1_6)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerStyle_6)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow0_7)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow1_7)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerStyle_7)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow0_8)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow1_8)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerStyle_8)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow0_9)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow1_9)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerStyle_9)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow0_10)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow1_10)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerStyle_10)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow0_11)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow1_11)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerStyle_11)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow0_12)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow1_12)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerStyle_12)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow0_13)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow1_13)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerStyle_13)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow0_14)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow1_14)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerStyle_14)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow0_15)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerRow1_15)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LottieLayerStyle_15)
            UNITY_INSTANCING_BUFFER_END(LottiePerInstance)

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float frame : TEXCOORD1;
                float layerOwner : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            void LoadLayerState(int owner, out float4 row0, out float4 row1, out float4 style)
            {
                row0 = float4(1.0, 0.0, 0.0, 0.0);
                row1 = float4(0.0, 1.0, 0.0, 0.0);
                style = 1.0;
                switch (owner)
                {
                    case 0: row0 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow0_0); row1 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow1_0); style = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerStyle_0); break;
                    case 1: row0 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow0_1); row1 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow1_1); style = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerStyle_1); break;
                    case 2: row0 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow0_2); row1 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow1_2); style = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerStyle_2); break;
                    case 3: row0 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow0_3); row1 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow1_3); style = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerStyle_3); break;
                    case 4: row0 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow0_4); row1 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow1_4); style = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerStyle_4); break;
                    case 5: row0 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow0_5); row1 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow1_5); style = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerStyle_5); break;
                    case 6: row0 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow0_6); row1 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow1_6); style = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerStyle_6); break;
                    case 7: row0 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow0_7); row1 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow1_7); style = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerStyle_7); break;
                    case 8: row0 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow0_8); row1 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow1_8); style = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerStyle_8); break;
                    case 9: row0 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow0_9); row1 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow1_9); style = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerStyle_9); break;
                    case 10: row0 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow0_10); row1 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow1_10); style = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerStyle_10); break;
                    case 11: row0 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow0_11); row1 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow1_11); style = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerStyle_11); break;
                    case 12: row0 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow0_12); row1 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow1_12); style = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerStyle_12); break;
                    case 13: row0 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow0_13); row1 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow1_13); style = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerStyle_13); break;
                    case 14: row0 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow0_14); row1 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow1_14); style = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerStyle_14); break;
                    case 15: row0 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow0_15); row1 = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerRow1_15); style = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieLayerStyle_15); break;
                }
            }

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionOS = input.positionOS.xyz;
                float selectedFrame = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieFrame);
                float useFrameSelection = UNITY_ACCESS_INSTANCED_PROP(
                    LottiePerInstance,
                    _LottieUseFrameSelection);
                int owner = (int)round(input.layerOwner);
                float4 layerRow0;
                float4 layerRow1;
                float4 layerStyle;
                LoadLayerState(owner, layerRow0, layerRow1, layerStyle);
                bool renderDriven = owner >= 0 && owner < 16 && layerRow0.w > 0.5;
                float visibleFrame = renderDriven ? layerRow1.w : selectedFrame;
                if (renderDriven)
                {
                    positionOS.xy = float2(
                        dot(layerRow0.xyz, float3(positionOS.xy, 1.0)),
                        dot(layerRow1.xyz, float3(positionOS.xy, 1.0)));
                }
                output.positionCS = TransformObjectToHClip(positionOS);
                if (useFrameSelection > 0.5 && abs(input.frame - visibleFrame) > 0.25)
                    output.positionCS = float4(2.0, 2.0, 0.0, 1.0);
                output.color = input.color;
                if (renderDriven)
                {
                    if (layerRow0.w > 1.5)
                        output.color.rgb = layerStyle.rgb;
                    output.color.a *= layerStyle.a;
                }
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half alpha = input.color.a * _Opacity;
                half4 vertexColor = half4(input.color.rgb * alpha, alpha);
                half4 textureColor = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half textureAlpha = textureColor.a * input.color.a * _Opacity;
                textureColor = half4(textureColor.rgb * input.color.rgb * textureAlpha, textureAlpha);
                return lerp(vertexColor, textureColor, _UseTexture);
            }
            ENDHLSL
        }
    }
}
