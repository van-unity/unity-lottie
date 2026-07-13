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

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Opacity;
                half _UseTexture;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(LottiePerInstance)
                UNITY_DEFINE_INSTANCED_PROP(float, _LottieFrame)
                UNITY_DEFINE_INSTANCED_PROP(float, _LottieUseFrameSelection)
            UNITY_INSTANCING_BUFFER_END(LottiePerInstance)

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float frame : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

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
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                float selectedFrame = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _LottieFrame);
                float useFrameSelection = UNITY_ACCESS_INSTANCED_PROP(
                    LottiePerInstance,
                    _LottieUseFrameSelection);
                if (useFrameSelection > 0.5 && abs(input.frame - selectedFrame) > 0.25)
                    output.positionCS = float4(2.0, 2.0, 0.0, 1.0);
                output.color = input.color;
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
