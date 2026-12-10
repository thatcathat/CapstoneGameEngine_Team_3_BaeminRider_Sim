// Hydrant water column: foam stripes race up a wobbling tube that frays at the top.
Shader "DeliveryRider/Incident Water"
{
    Properties
    {
        [HideInInspector] _Clock ("Seconds", Float) = 0
        [HideInInspector] _Flow ("Flow", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "IncidentFx.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float _Clock;
            float _Flow;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float facing : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                float y = input.uv.y, angle = input.uv.x * 6.28318;
                float width = lerp(0.19, 0.38, smoothstep(0.0, 0.85, y)) + 0.25 * pow(max(y, 0.0001), 7.0);
                width *= lerp(0.45, 1.0, _Flow);
                width *= 1.0 + 0.13 * sin(angle * 3.0 + y * 13.0 - _Clock * 17.0) + 0.09 * sin(angle * 5.0 - y * 21.0 - _Clock * 24.0);
                float3 positionWS = TransformObjectToWorld(float3(input.positionOS.x * width, input.positionOS.y, input.positionOS.z * width));
                float3 outward = TransformObjectToWorldDir(float3(input.positionOS.x, 0.0, input.positionOS.z));
                Varyings output;
                output.facing = abs(dot(outward, normalize(_WorldSpaceCameraPos - positionWS)));
                output.positionCS = TransformWorldToHClip(IncidentBend(positionWS));
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float angle = input.uv.x * 6.28318, y = input.uv.y;
                clip(0.86 + 0.07 * sin(angle * 5.0 + _Clock * 15.0) + 0.05 * sin(angle * 11.0 - _Clock * 23.0) - y);
                float stripe = sin(angle * 4.0 + sin(y * 9.0 - _Clock * 13.0) * 1.3 + y * 2.0) + 0.6 * sin(angle * 9.0 - y * 16.0 + _Clock * 21.0);
                // Display colours from the approved HTML preview, converted to linear below.
                float3 white = float3(1.0, 1.0, 1.0);
                float3 color = lerp(float3(0.30, 0.70, 0.93), float3(0.58, 0.87, 0.98), smoothstep(-0.5, 0.1, stripe));
                color = lerp(color, white, smoothstep(0.55, 0.75, stripe));
                color = lerp(color, white, 0.75 * smoothstep(0.62, 1.0, y));
                color = lerp(color, float3(0.93, 0.98, 1.0), pow(1.0 - saturate(input.facing), 2.0) * 0.7);
                return half4(SRGBToLinear(color) * lerp(IncidentFlatLight(), white, 0.2), 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
