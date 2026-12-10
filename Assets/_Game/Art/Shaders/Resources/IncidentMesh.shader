// Opaque event particles drawn by IncidentFx: cloud puffs, rubble, water drops and confetti.
Shader "DeliveryRider/Incident Mesh"
{
    Properties
    {
        _Gloss ("Highlight", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "IncidentFx.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float _Gloss;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                nointerpolation float4 color : TEXCOORD2;
            };

            Varyings Vert(Attributes input, uint id : SV_InstanceID)
            {
                IncidentInstance item = _Instances[id];
                Varyings output;
                output.positionWS = IncidentBend(item.position + IncidentRotate(item.rotation, input.positionOS * item.scale));
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = IncidentRotate(item.rotation, input.normalOS / max(abs(item.scale), 0.0001));
                output.color = float4(item.color.rgb, item.extra);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normalWS);
                float3 view = normalize(_WorldSpaceCameraPos - input.positionWS);
                float3 light = lerp(IncidentLight(normal), float3(1.0, 1.0, 1.0), input.color.a);
                float3 color = input.color.rgb * light;
                float highlight = pow(saturate(dot(normal, normalize(view + _IncidentSunDirection))), 48.0);
                color += _Gloss * (highlight + 0.25 * pow(1.0 - saturate(dot(normal, view)), 3.0)) * IncidentFlatLight();
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
