#ifndef DELIVERY_BACKGROUND_LOOK_INCLUDED
#define DELIVERY_BACKGROUND_LOOK_INCLUDED
#include "DaySkyFog.hlsl"

// BackgroundLook sets these globals; existing Curved Lit, clouds and UI never read them.
float _BackgroundLookEnabled;
float4 _BackgroundLook; // toon, warmth, vibrance, atmosphere (approved 0..1 values)

half4 BackgroundFragmentPBR(InputData inputData, SurfaceData surfaceData)
{
    half4 original = UniversalFragmentPBR(inputData, surfaceData);
    if (_BackgroundLookEnabled < 0.5) return original;
    Light sun = GetMainLight(inputData.shadowCoord);
    float direct = saturate(dot(normalize(inputData.normalWS), sun.direction)) * sun.shadowAttenuation;
    // Three broad lighting levels, blended with the original light to retain readable low-poly faces.
    float band = floor(direct * 2.0 + 0.5) * 0.5;
    float ratio = (0.58 + band * 0.42) / (0.58 + direct * 0.42);
    half3 color = max(original.rgb - surfaceData.emission, 0.0);
    color *= lerp(1.0, ratio, _BackgroundLook.x);
    float shadow = 1.0 - smoothstep(0.22, 0.66, direct);
    color *= lerp(half3(1,1,1), half3(0.78,0.94,1.23), shadow * (0.32 + _BackgroundLook.x * 0.54));
    color *= lerp(half3(1,1,1), half3(1.12,1.045,0.89), smoothstep(0.15,0.75,direct) * _BackgroundLook.y);
    float grey = dot(color, float3(0.2126,0.7152,0.0722));
    color = max(lerp(grey.xxx, color, 1.0 + _BackgroundLook.z * 0.48), 0.0);
    // Lamps and evening windows keep their authored emission and runtime switching.
    return half4(color + surfaceData.emission, original.a);
}

float3 BackgroundFogMix(float3 color, float fogCoord, float3 positionWS)
{
    if (_DayFog.y <= 0.0 || !IsFogEnabled()) return MixFogColor(color, unity_FogColor.rgb, fogCoord);
    float3 offset = positionWS - _WorldSpaceCameraPos;
    float range = length(offset);
    float density = _BackgroundLookEnabled > 0.5 ? lerp(0.45,1.5,_BackgroundLook.w) : 1.0;
    float depth = max(range - _DayFog.x, 0.0) * _DayFog.y * density;
    float height = max(positionWS.y + CurvedWorldDrop(positionWS), 0.0);
    float thin = lerp(1.0, exp(-height * _DayFog.w), _DayFog.z);
    float fog = 1.0 - exp(-3.9 * depth * depth * thin);
    float3 blueHaze = lerp(unity_FogColor.rgb, _DaySkyZenith.rgb, _DaySkyGlow.a);
    return lerp(color, lerp(blueHaze, DaySkyBehind(offset / max(range,0.001)), fog), fog);
}
#endif
