// See-through event particles drawn by IncidentFx: billboards, streaks and marks lying on the ground.
Shader "DeliveryRider/Incident Sprite"
{
    Properties
    {
        [MainTexture] _MainTex ("Picture", 2D) = "white" {}
        _SceneLight ("Follow Scene Light", Range(0, 1)) = 0
        [HideInInspector] _DestinationBlend ("Destination Blend", Float) = 10
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha [_DestinationBlend], Zero One
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "IncidentFx.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            float _SceneLight;
            float _DestinationBlend;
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
                nointerpolation float4 color : TEXCOORD1;
            };

            Varyings Vert(Attributes input, uint id : SV_InstanceID)
            {
                IncidentInstance item = _Instances[id];
                float3 positionWS = IncidentBend(item.position + IncidentRotate(item.rotation, input.positionOS * item.scale));
                Varyings output;
                output.positionCS = TransformWorldToHClip(positionWS);
                // Only the depth moves toward the camera: ground marks stay put but win over the coarse bent road.
                float4 nearer = TransformWorldToHClip(positionWS + normalize(_WorldSpaceCameraPos - positionWS) * item.extra);
                if (nearer.w > 0.01) output.positionCS.z = nearer.z / nearer.w * output.positionCS.w;
                output.uv = input.uv;
                output.color = item.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float4 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * input.color;
                color.rgb *= lerp(float3(1.0, 1.0, 1.0), IncidentFlatLight(), _SceneLight);
                return half4(color);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
