Shader "BabyCheese/Lottie/UI"
{
    Properties
    {
        [PerRendererData] _MainTex("Texture", 2D) = "white" {}
        _Color("Tint", Color) = (1,1,1,1)
        [HideInInspector] _UseTexture("Use Texture", Float) = 0
        [HideInInspector] _LottieGradientAtlas("Gradient Stops", 2D) = "white" {}
        [HideInInspector] _StencilComp("Stencil Comparison", Float) = 8
        [HideInInspector] _Stencil("Stencil ID", Float) = 0
        [HideInInspector] _StencilOp("Stencil Operation", Float) = 0
        [HideInInspector] _StencilWriteMask("Stencil Write Mask", Float) = 255
        [HideInInspector] _StencilReadMask("Stencil Read Mask", Float) = 255
        [HideInInspector] _ColorMask("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "LottieUI"

            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            sampler2D _MainTex;
            sampler2D _LottieGradientAtlas;
            float4 _LottieGradientAtlas_TexelSize;
            fixed4 _Color;
            float4 _ClipRect;
            float _UIMaskSoftnessX;
            float _UIMaskSoftnessY;
            float _UseTexture;
            int _UIVertexColorAlwaysGammaSpace;

            struct Attributes
            {
                float4 positionOS : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float frame : TEXCOORD1;
                float layerOwner : TEXCOORD2;
                float3 gradient : TEXCOORD3;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 gradientCoordinate : TEXCOORD1;
                nointerpolation float gradientSelector : TEXCOORD2;
                float4 mask : TEXCOORD3;
            };

            float3 LottieSrgbToLinear(float3 encoded)
            {
                float3 low = encoded / 12.92;
                float3 high = pow(max((encoded + 0.055) / 1.055, 0.0), 2.4);
                return lerp(low, high, step(0.04045, encoded));
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = UnityObjectToClipPos(input.positionOS);
                #if !defined(UNITY_COLORSPACE_GAMMA)
                if (_UIVertexColorAlwaysGammaSpace)
                    input.color.rgb = LottieSrgbToLinear(input.color.rgb);
                #endif
                output.color = input.color;
                output.uv = input.uv;
                output.gradientCoordinate = input.gradient.xy;
                output.gradientSelector = input.gradient.z;

                float2 pixelSize = output.positionCS.w;
                pixelSize /= abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));
                float4 clampedRect = clamp(_ClipRect, -2e10, 2e10);
                output.mask = float4(
                    input.positionOS.xy * 2 - clampedRect.xy - clampedRect.zw,
                    0.25 / (0.25 * float2(_UIMaskSoftnessX, _UIMaskSoftnessY) +
                            abs(pixelSize.xy)));
                return output;
            }

            uint DecodeRawUInt(float4 encoded)
            {
                uint4 bytes = (uint4)round(saturate(encoded) * 255.0);
                return bytes.x | (bytes.y << 8) | (bytes.z << 16) | (bytes.w << 24);
            }

            float LoadRawFloat(int column, int row)
            {
                return asfloat(DecodeRawUInt(tex2Dlod(
                    _LottieGradientAtlas,
                    float4(
                        (column + 0.5) * _LottieGradientAtlas_TexelSize.x,
                        (row + 0.5) * _LottieGradientAtlas_TexelSize.y,
                        0,
                        0))));
            }

            float4 LoadAtlas(int column, int row)
            {
                return tex2Dlod(
                    _LottieGradientAtlas,
                    float4(
                        (column + 0.5) * _LottieGradientAtlas_TexelSize.x,
                        (row + 0.5) * _LottieGradientAtlas_TexelSize.y,
                        0,
                        0));
            }

            float4 SampleGradientColor(float progress, int row, int count)
            {
                int firstColumn = 4;
                float previousOffset = LoadRawFloat(firstColumn, row);
                float4 previousColor = LoadAtlas(firstColumn + 1, row);
                if (progress < previousOffset)
                    return previousColor;
                [loop]
                for (int stopIndex = 1; stopIndex < 64; stopIndex++)
                {
                    if (stopIndex >= count)
                        break;
                    int column = firstColumn + stopIndex * 2;
                    float offset = LoadRawFloat(column, row);
                    float4 color = LoadAtlas(column + 1, row);
                    if (progress < offset)
                    {
                        float range = offset - previousOffset;
                        return lerp(previousColor, color,
                            range > 0.0 ? (progress - previousOffset) / range : 1.0);
                    }
                    previousOffset = offset;
                    previousColor = color;
                }
                return previousColor;
            }

            float SampleGradientOpacity(float progress, int row, int count, int maximumStops)
            {
                int firstColumn = 4 + maximumStops * 2;
                float previousOffset = LoadRawFloat(firstColumn, row);
                float previousOpacity = LoadAtlas(firstColumn + 1, row).r;
                if (progress < previousOffset)
                    return previousOpacity;
                [loop]
                for (int stopIndex = 1; stopIndex < 64; stopIndex++)
                {
                    if (stopIndex >= count)
                        break;
                    int column = firstColumn + stopIndex * 2;
                    float offset = LoadRawFloat(column, row);
                    float opacity = LoadAtlas(column + 1, row).r;
                    if (progress < offset)
                    {
                        float range = offset - previousOffset;
                        return lerp(previousOpacity, opacity,
                            range > 0.0 ? (progress - previousOffset) / range : 1.0);
                    }
                    previousOffset = offset;
                    previousOpacity = opacity;
                }
                return previousOpacity;
            }

            float RadialGradientProgress(float2 coordinate, float2 focalPoint)
            {
                float2 ray = coordinate - focalPoint;
                float a = dot(ray, ray);
                if (a <= 0.0000001)
                    return 0.0;
                float b = 2.0 * dot(focalPoint, ray);
                float c = dot(focalPoint, focalPoint) - 1.0;
                float intersection = (-b + sqrt(max(0.0, b * b - 4.0 * a * c))) / (2.0 * a);
                return intersection > 0.0000001 ? rcp(intersection) : 0.0;
            }

            float4 SampleLottieGradient(float2 coordinate, float selector)
            {
                int signedSelector = (int)round(selector);
                int row = abs(signedSelector) - 1;
                int colorCount = clamp((int)DecodeRawUInt(LoadAtlas(0, row)), 1, 64);
                int opacityCount = clamp((int)DecodeRawUInt(LoadAtlas(1, row)), 1, 64);
                float progress = coordinate.x;
                if (signedSelector < 0)
                    progress = RadialGradientProgress(
                        coordinate,
                        float2(LoadRawFloat(2, row), LoadRawFloat(3, row)));
                progress = saturate(progress);
                uint atlasWidth = (uint)round(_LottieGradientAtlas_TexelSize.z);
                int maximumStops = (int)max(1u, (atlasWidth > 4u ? atlasWidth - 4u : 4u) >> 2u);
                float4 color = SampleGradientColor(progress, row, colorCount);
                color.a = SampleGradientOpacity(progress, row, opacityCount, maximumStops);
                return color;
            }

            fixed4 Frag(Varyings input) : SV_Target
            {
                fixed4 outputColor;
                if (_UseTexture > 0.5)
                {
                    fixed4 textureColor = tex2D(_MainTex, input.uv);
                    fixed alpha = textureColor.a * input.color.a * _Color.a;
                    outputColor = fixed4(textureColor.rgb * input.color.rgb * _Color.rgb * alpha, alpha);
                }
                else
                {
                    fixed4 paintColor = input.color;
                    if (abs(input.gradientSelector) > 0.5)
                    {
                        paintColor = SampleLottieGradient(
                            input.gradientCoordinate,
                            input.gradientSelector);
                        #if !defined(UNITY_COLORSPACE_GAMMA)
                        paintColor.rgb = LottieSrgbToLinear(paintColor.rgb);
                        #endif
                        paintColor *= input.color;
                    }
                    paintColor *= _Color;
                    outputColor = fixed4(paintColor.rgb * paintColor.a, paintColor.a);
                }

                #ifdef UNITY_UI_CLIP_RECT
                float2 clipFactor = saturate(
                    (_ClipRect.zw - _ClipRect.xy - abs(input.mask.xy)) * input.mask.zw);
                outputColor *= clipFactor.x * clipFactor.y;
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(outputColor.a - 0.001);
                #endif
                return outputColor;
            }
            ENDCG
        }
    }
}
