#ifndef DELIVERY_EVENING_WINDOW_INCLUDED
#define DELIVERY_EVENING_WINDOW_INCLUDED

float4 _WindowNightTiming; // timeline, dusk start, fade duration, four onset groups
float4 _WindowNightWarm;   // warm tint, emission strength
static half4 eveningWindowData;

void InitializeEveningWindowSurface(float2 uv, out SurfaceData surface)
{
    InitializeStandardLitSurfaceData(uv, surface);
    int group = (int)round(eveningWindowData.r * 255.0) - 1;
    // Zero marks an unoccupied room; ordinary meshes have no valid label.
    if (group < 0 || group > 3 || eveningWindowData.a < .5 || _WindowNightWarm.a <= 0) return;
    float onset = _WindowNightTiming.y + group * _WindowNightTiming.w + eveningWindowData.b * .016;
    float blend = saturate((_WindowNightTiming.x - onset) / max(_WindowNightTiming.z, .01));
    blend = blend * blend * (3 - 2 * blend);
    half3 warm = _WindowNightWarm.rgb;
    warm.g *= lerp(.94, 1.08, eveningWindowData.b);
    half3 tint = lerp(warm, half3(.80, .88, 1.0), smoothstep(.84, 1.0, eveningWindowData.b));
    float brightness = lerp(.75, 1.15, eveningWindowData.g);
    surface.albedo = lerp(surface.albedo, tint * .55, blend);
    surface.emission += tint * (_WindowNightWarm.a * brightness * blend);
}
#endif
