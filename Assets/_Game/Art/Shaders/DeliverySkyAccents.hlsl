#ifndef DELIVERY_RIDER_SKY_ACCENTS_INCLUDED
#define DELIVERY_RIDER_SKY_ACCENTS_INCLUDED

half4 DeliverySkyAccentPBR(InputData inputData, SurfaceData surface)
{
    half3 normal = inputData.normalWS;
    half3 view = inputData.viewDirectionWS;
    half facing = saturate(dot(normal, view));
    half3 sky = lerp(half3(0.24, 0.42, 0.63), max(_DaySkyZenith.rgb, half3(0.23, 0.37, 0.55)), saturate(_DaySkyZenith.a));

#if defined(_VEHICLE_SKY_REFLECTION)
    // Each window is its own renderer. Unbend the sample so the gradient stays attached at a distance.
    float height = inputData.positionWS.y + CurvedWorldDrop(inputData.positionWS);
    float paneHeight = max(unity_RendererBounds_Max.y - unity_RendererBounds_Min.y, 0.01);
    half upper = smoothstep(0.20, 0.94, (height - unity_RendererBounds_Min.y) / paneHeight);
    half3 reflected = reflect(-view, normal);
    half skyward = smoothstep(-0.48, 0.56, reflected.y);
    half grazing = 1.0 - facing;
    // Keep the opaque tint and bottom edge; mimic a broad sky reflection without a probe or a sun glint.
    surface.emission += sky * upper * (0.17 + 0.16 * skyward + 0.07 * grazing * grazing);
#elif defined(_RIDER_SKY_FILL)
    Light sun = GetMainLight(inputData.shadowCoord);
    half direct = saturate(dot(normal, sun.direction)) * sun.shadowAttenuation * saturate(Luminance(sun.color));
    half upper = smoothstep(0.23, 0.92, normal.y);
    half rim = 1.0 - facing;
    // The shirt shoulder and the carried bag's lid catch a little blue fill; vertical or sunlit faces get less.
    surface.emission += sky * upper * lerp(1.0, 0.22, direct) * (0.075 + 0.075 * rim * rim);
#endif

    return UniversalFragmentPBR(inputData, surface);
}

#endif
