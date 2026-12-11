#ifndef DELIVERY_RIDER_CURVED_WORLD_INCLUDED
#define DELIVERY_RIDER_CURVED_WORLD_INCLUDED

// Set every frame by CurvedWorld.cs. Zero curvature (edit mode, other scenes) leaves meshes untouched.
float3 _CurvedWorldPivot;
float _CurvedWorldCurvature;

// Per-renderer property block; zero by default, including all scenery and edit-mode rendering.
// Keep opaque depth/shadow passes and their ordering while fading actor coverage from 60 to 70 m.
float _ActorDistanceFade;
void ActorDistanceClip(float4 positionCS)
{
    if (_ActorDistanceFade <= 0.0) return;
    float noise = frac(52.9829189 * frac(dot(floor(positionCS.xy), float2(0.06711056, 0.00583715))));
    clip(1.0 - _ActorDistanceFade - noise - 0.00001);
}

// The rendered world drops with the squared horizontal distance from the pivot. Rendering only: physics stays flat.
// Keep in step with CurvedWorld.Bend.
float CurvedWorldDrop(float3 positionWS)
{
    float2 offset = positionWS.xz - _CurvedWorldPivot.xz;
    return dot(offset, offset) * _CurvedWorldCurvature;
}

float3 CurvedWorldBendObject(float3 positionOS)
{
    float drop = CurvedWorldDrop(TransformObjectToWorld(positionOS));
    return positionOS - TransformWorldToObjectDir(float3(0.0, drop, 0.0), false);
}

#endif
