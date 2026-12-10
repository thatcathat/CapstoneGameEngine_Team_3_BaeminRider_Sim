#ifndef DELIVERY_RIDER_INCIDENT_FX_INCLUDED
#define DELIVERY_RIDER_INCIDENT_FX_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
#include "../CurvedWorld.hlsl"

// One particle, filled by IncidentFx.cs (keep in step with IncidentFx.Instance). Read by SV_InstanceID, so no
// instancing keyword is needed and builds cannot strip the variant.
struct IncidentInstance
{
    float3 position;
    float extra;    // Mesh: share of its own light. Sprite: metres of depth bias toward the camera.
    float4 rotation;
    float3 scale;
    float unused;
    float4 color;   // Linear.
};
StructuredBuffer<IncidentInstance> _Instances;

// Set every frame by IncidentFx.cs from the same ambient and sun the rider's dust uses.
float3 _IncidentAmbient, _IncidentSun, _IncidentSunDirection;

float3 IncidentRotate(float4 q, float3 v) { return v + 2.0 * cross(q.xyz, cross(q.xyz, v) + q.w * v); }

float3 IncidentBend(float3 positionWS)
{
    positionWS.y -= CurvedWorldDrop(positionWS);
    return positionWS;
}

// Wrapped light with a soft ramp, like Cloud.shader.
float3 IncidentLight(float3 normalWS)
{
    return _IncidentAmbient + _IncidentSun * smoothstep(0.05, 0.75, dot(normalWS, _IncidentSunDirection) * 0.5 + 0.5);
}

float3 IncidentFlatLight() { return min(1.0, _IncidentAmbient + _IncidentSun * 0.8); }

#endif
