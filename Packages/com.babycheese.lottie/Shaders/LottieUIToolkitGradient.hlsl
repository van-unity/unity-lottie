#ifndef BABYCHEESE_LOTTIE_UITOOLKIT_GRADIENT_INCLUDED
#define BABYCHEESE_LOTTIE_UITOOLKIT_GRADIENT_INCLUDED

// The atlas stores the imported stops and IEEE offsets verbatim. Sampling stops in
// the fragment stage preserves coincident stops and focal radial gradients at any scale.
uint LottieUIToolkitRawUInt(float4 encoded)
{
    uint4 bytes = (uint4)round(saturate(encoded) * 255.0);
    return bytes.x | (bytes.y << 8) | (bytes.z << 16) | (bytes.w << 24);
}

float4 LottieUIToolkitLoad(UnityTexture2D atlas, int column, int row)
{
    return SAMPLE_TEXTURE2D_LOD(atlas.tex, atlas.samplerstate,
        (float2(column, row) + 0.5) * atlas.texelSize.xy, 0);
}

float LottieUIToolkitOffset(UnityTexture2D atlas, int column, int row)
{
    return asfloat(LottieUIToolkitRawUInt(LottieUIToolkitLoad(atlas, column, row)));
}

float4 LottieUIToolkitStops(UnityTexture2D atlas, float progress, int row, int firstColumn, int count)
{
    float previousOffset = LottieUIToolkitOffset(atlas, firstColumn, row);
    float4 previous = LottieUIToolkitLoad(atlas, firstColumn + 1, row);
    if (progress < previousOffset) return previous;
    [loop]
    for (int i = 1; i < 64; i++)
    {
        if (i >= count) break;
        int column = firstColumn + i * 2;
        float offset = LottieUIToolkitOffset(atlas, column, row);
        float4 color = LottieUIToolkitLoad(atlas, column + 1, row);
        if (progress < offset)
        {
            float range = offset - previousOffset;
            return lerp(previous, color, range > 0.0 ? (progress - previousOffset) / range : 1.0);
        }
        previousOffset = offset;
        previous = color;
    }
    return previous;
}

void LottieUIToolkitGradient_float(UnityTexture2D Atlas, float Selector,
    float2 Coordinate, float4 Tint, float4 Bounds, out float3 Color, out float Alpha)
{
    Coordinate = Bounds.xy + Coordinate * Bounds.zw;
    int signedSelector = (int)round(Selector);
    int row = abs(signedSelector) - 1;
    int colors = clamp((int)LottieUIToolkitRawUInt(LottieUIToolkitLoad(Atlas, 0, row)), 1, 64);
    int opacities = clamp((int)LottieUIToolkitRawUInt(LottieUIToolkitLoad(Atlas, 1, row)), 1, 64);
    float progress = Coordinate.x;
    if (signedSelector < 0)
    {
        float2 focal = float2(LottieUIToolkitOffset(Atlas, 2, row), LottieUIToolkitOffset(Atlas, 3, row));
        float2 ray = Coordinate - focal;
        float a = dot(ray, ray);
        float b = 2.0 * dot(focal, ray);
        float c = dot(focal, focal) - 1.0;
        float intersection = a > 0.0000001
            ? (-b + sqrt(max(0.0, b * b - 4.0 * a * c))) / (2.0 * a) : 0.0;
        progress = intersection > 0.0000001 ? rcp(intersection) : 0.0;
    }
    progress = saturate(progress);
    int maximumStops = max(1, ((int)round(Atlas.texelSize.z) - 4) / 4);
    float4 paint = LottieUIToolkitStops(Atlas, progress, row, 4, colors);
    paint.a = LottieUIToolkitStops(Atlas, progress, row, 4 + maximumStops * 2, opacities).r;
#if !defined(UNITY_COLORSPACE_GAMMA) && !defined(_UIE_FORCE_GAMMA)
    float3 low = paint.rgb / 12.92;
    float3 high = pow(max((paint.rgb + 0.055) / 1.055, 0.0), 2.4);
    paint.rgb = lerp(low, high, step(0.04045, paint.rgb));
#endif
    Color = paint.rgb * Tint.rgb;
    Alpha = paint.a * Tint.a;
}
#endif
