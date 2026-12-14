Shader "BabyCheese/Lottie/Unlit"
{
    Properties
    {
        _Opacity("Opacity", Range(0, 1)) = 1
        _MainTex("Texture", 2D) = "white" {}
        [HideInInspector] _UseTexture("Use Texture", Float) = 0
        [Toggle(_LOTTIE_LIT)] _LottieLit("Lit", Float) = 0
        [HideInInspector] _LottieGradientAtlas("Gradient Stops", 2D) = "white" {}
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
            #pragma shader_feature_local_fragment _LOTTIE_LIT
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Opacity;
                half _LottieLit;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(LottiePerInstance)
                UNITY_DEFINE_INSTANCED_PROP(float, _UseTexture)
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
            TEXTURE2D(_LottieGradientAtlas);
            float4 _LottieGradientAtlas_TexelSize;

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float frame : TEXCOORD1;
                float layerOwner : TEXCOORD2;
                float2 gradientCoordinate : TEXCOORD3;
                float gradientSelector : TEXCOORD4;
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
                float2 gradientCoordinate : TEXCOORD1;
                nointerpolation float gradientSelector : TEXCOORD2;
                float3 positionWS : TEXCOORD3;
                half3 normalWS : TEXCOORD4;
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
                output.positionWS = TransformObjectToWorld(positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                if (useFrameSelection > 0.5 && abs(input.frame - visibleFrame) > 0.25)
                    output.positionCS = float4(2.0, 2.0, 0.0, 1.0);
                // Imported Lottie geometry lies in the local XY plane. Its front-face
                // winding points toward local -Z, matching the native quad and billboard.
                output.normalWS = TransformObjectToWorldNormal(float3(0.0, 0.0, -1.0));
                output.color = input.color;
                if (abs(input.gradientSelector) > 0.5)
                {
                    // Runtime morph vertices use owner -2 so their evaluated opacity can
                    // multiply the composition-in gradient atlas without changing baked vertices.
                    output.color = owner == -2
                        ? half4(1.0, 1.0, 1.0, input.color.a)
                        : half4(1.0, 1.0, 1.0, 1.0);
                }
                if (renderDriven)
                {
                    if (layerRow0.w > 1.5)
                        output.color.rgb = layerStyle.rgb;
                    output.color.a *= layerStyle.a;
                }
                output.uv = input.uv;
                output.gradientCoordinate = input.gradientCoordinate;
                output.gradientSelector = input.gradientSelector;
                return output;
            }

            uint DecodeRawUInt(float4 encoded)
            {
                uint4 bytes = (uint4)round(saturate(encoded) * 255.0);
                return bytes.x | (bytes.y << 8) | (bytes.z << 16) | (bytes.w << 24);
            }

            float LoadRawFloat(int column, int row)
            {
                return asfloat(DecodeRawUInt(
                    LOAD_TEXTURE2D(_LottieGradientAtlas, int2(column, row))));
            }

            float4 SampleGradientColor(float progress, int row, int count)
            {
                int firstColumn = 4;
                float previousOffset = LoadRawFloat(firstColumn, row);
                float4 previousColor = LOAD_TEXTURE2D(
                    _LottieGradientAtlas,
                    int2(firstColumn + 1, row));
                if (progress < previousOffset)
                    return previousColor;

                [loop]
                for (int stopIndex = 1; stopIndex < 64; stopIndex++)
                {
                    if (stopIndex >= count)
                        break;
                    int column = firstColumn + stopIndex * 2;
                    float offset = LoadRawFloat(column, row);
                    float4 color = LOAD_TEXTURE2D(
                        _LottieGradientAtlas,
                        int2(column + 1, row));
                    if (progress < offset)
                    {
                        float range = offset - previousOffset;
                        float local = range > 0.0
                            ? (progress - previousOffset) / range
                            : 1.0;
                        return lerp(previousColor, color, local);
                    }
                    previousOffset = offset;
                    previousColor = color;
                }
                return previousColor;
            }

            float SampleGradientOpacity(
                float progress,
                int row,
                int count,
                int maximumStops)
            {
                int firstColumn = 4 + maximumStops * 2;
                float previousOffset = LoadRawFloat(firstColumn, row);
                float previousOpacity = LOAD_TEXTURE2D(
                    _LottieGradientAtlas,
                    int2(firstColumn + 1, row)).r;
                if (progress < previousOffset)
                    return previousOpacity;

                [loop]
                for (int stopIndex = 1; stopIndex < 64; stopIndex++)
                {
                    if (stopIndex >= count)
                        break;
                    int column = firstColumn + stopIndex * 2;
                    float offset = LoadRawFloat(column, row);
                    float opacity = LOAD_TEXTURE2D(
                        _LottieGradientAtlas,
                        int2(column + 1, row)).r;
                    if (progress < offset)
                    {
                        float range = offset - previousOffset;
                        float local = range > 0.0
                            ? (progress - previousOffset) / range
                            : 1.0;
                        return lerp(previousOpacity, opacity, local);
                    }
                    previousOffset = offset;
                    previousOpacity = opacity;
                }
                return previousOpacity;
            }

            float RadialGradientProgress(float2 coordinate, float2 focalPoint)
            {
                float2 ray = coordinate - focalPoint;
                float quadraticA = dot(ray, ray);
                if (quadraticA <= 0.0000001)
                    return 0.0;
                float quadraticB = 2.0 * dot(focalPoint, ray);
                float quadraticC = dot(focalPoint, focalPoint) - 1.0;
                float discriminant = quadraticB * quadraticB -
                                     4.0 * quadraticA * quadraticC;
                float intersection =
                    (-quadraticB + sqrt(max(0.0, discriminant))) /
                    (2.0 * quadraticA);
                return intersection > 0.0000001 ? rcp(intersection) : 0.0;
            }

            float4 SampleLottieGradient(float2 coordinate, float selector)
            {
                int signedSelector = (int)round(selector);
                int row = abs(signedSelector) - 1;
                int colorCount = clamp(
                    (int)DecodeRawUInt(LOAD_TEXTURE2D(
                        _LottieGradientAtlas,
                        int2(0, row))),
                    1,
                    64);
                int opacityCount = clamp(
                    (int)DecodeRawUInt(LOAD_TEXTURE2D(
                        _LottieGradientAtlas,
                        int2(1, row))),
                    1,
                    64);
                float progress = coordinate.x;
                if (signedSelector < 0)
                {
                    float2 focalPoint = float2(
                        LoadRawFloat(2, row),
                        LoadRawFloat(3, row));
                    progress = RadialGradientProgress(coordinate, focalPoint);
                }
                progress = saturate(progress);
                uint atlasWidth = (uint)round(_LottieGradientAtlas_TexelSize.z);
                uint stopColumns = atlasWidth > 4u ? atlasWidth - 4u : 4u;
                int maximumStops = (int)max(1u, stopColumns >> 2u);
                float4 color = SampleGradientColor(progress, row, colorCount);
                color.a = SampleGradientOpacity(
                    progress,
                    row,
                    opacityCount,
                    maximumStops);
                return color;
            }

            float3 LottieSrgbToLinear(float3 encoded)
            {
                float3 low = encoded / 12.92;
                float3 high = pow(max((encoded + 0.055) / 1.055, 0.0), 2.4);
                return lerp(low, high, step(0.04045, encoded));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float useTexture = UNITY_ACCESS_INSTANCED_PROP(LottiePerInstance, _UseTexture);
                half4 outputColor;
                UNITY_BRANCH
                if (useTexture > 0.5)
                {
                    half4 textureColor = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                    half textureAlpha = textureColor.a * input.color.a * _Opacity;
                    outputColor = half4(
                        textureColor.rgb * input.color.rgb * textureAlpha,
                        textureAlpha);
                }
                else
                {
                    half4 paintColor = input.color;
                    if (abs(input.gradientSelector) > 0.5)
                    {
                        paintColor = SampleLottieGradient(
                            input.gradientCoordinate,
                            input.gradientSelector);
                        paintColor.a *= input.color.a;
                    }
#if !defined(UNITY_COLORSPACE_GAMMA)
                    // Lottie JSON and ThorVG surface bytes are sRGB. Interpolate stop bytes in
                    // their source space, then decode once just like the native texture sampler.
                    paintColor.rgb = LottieSrgbToLinear(paintColor.rgb);
#endif
                    half alpha = paintColor.a * _Opacity;
                    outputColor = half4(paintColor.rgb * alpha, alpha);
                }
#if defined(_LOTTIE_LIT)
                half3 normalWS = normalize(input.normalWS);
                half3 directionToCameraWS = normalize(_WorldSpaceCameraPos.xyz - input.positionWS);
                if (dot(normalWS, directionToCameraWS) < 0.0h)
                    normalWS = -normalWS;
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half diffuse = saturate(dot(normalWS, mainLight.direction));
                half3 illumination = max(
                    0.0h,
                    SampleSH(normalWS) +
                    mainLight.color *
                    (diffuse * mainLight.distanceAttenuation * mainLight.shadowAttenuation));
                // The shader outputs premultiplied alpha. Lighting changes only the
                // premultiplied RGB energy; coverage remains the Lottie paint alpha.
                outputColor.rgb *= illumination;
#endif
                return outputColor;
            }
            ENDHLSL
        }
    }
}
