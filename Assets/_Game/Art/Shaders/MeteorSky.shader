Shader "DeliveryRider/MeteorSky"
{
    Properties
    {
        _BaseColor("Colour", Color) = (1,1,1,1)
        [HDR] _EmissionColor("Emission", Color) = (0,0,0,0)
        _CurveShare("World curvature share", Range(0,1)) = 0.1
        _Lit("Main light shading", Range(0,1)) = 1
        _VertexHeat("Vertex fissure heat", Range(0,1)) = 0
        [HDR] _LeadingHeatColor("Leading surface heat", Color) = (0,0,0,0)
        _HeatDirection("Fall direction (world)", Vector) = (0,-1,0,0)
        _TrailFeather("Soft trail edges", Range(0,1)) = 0
        _RoundParticle("Soft particle shape", Range(0,1)) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend("Source blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend("Destination blend", Float) = 0
        [Enum(Off,0,On,1)] _ZWrite("Depth write", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "CurvedWorld.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _EmissionColor;
                float _CurveShare;
                half _Lit;
                half _VertexHeat;
                half4 _LeadingHeatColor;
                float4 _HeatDirection;
                half _TrailFeather;
                half _RoundParticle;
            CBUFFER_END
            struct Attributes { float3 positionOS:POSITION; float3 normalOS:NORMAL; half4 color:COLOR; float2 uv:TEXCOORD0; };
            struct Varyings { float4 positionCS:SV_POSITION; half3 normalWS:TEXCOORD0; half4 color:COLOR; half heat:TEXCOORD1; float2 uv:TEXCOORD2; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS);
                positionWS.y -= CurvedWorldDrop(positionWS) * _CurveShare;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color * _BaseColor;
                output.heat = input.uv.x;
                output.uv = input.uv;
                return output;
            }
            half4 Frag(Varyings input):SV_Target
            {
                Light sun = GetMainLight();
                half diffuse = saturate(dot(input.normalWS, sun.direction));
                half3 lighting = lerp(half3(1,1,1), half3(0.35,0.35,0.35) + sun.color * diffuse * 0.65, _Lit);
                // Only the rock enables the vertex mask. Trails and beacons keep their original uniform emission.
                half crack = saturate(input.heat);
                half3 emission = _EmissionColor.rgb * lerp(half3(1,1,1), input.color.rgb * crack, _VertexHeat);
                half leading = pow(saturate(dot(input.normalWS, _HeatDirection.xyz)), 3.0);
                emission += _LeadingHeatColor.rgb * leading * (1.0 - crack) * _VertexHeat;
                half edge = saturate(1.0 - abs(input.uv.y * 2.0 - 1.0));
                half radial = saturate(1.0 - length(input.uv * 2.0 - 1.0));
                half alpha = input.color.a * lerp(1.0, edge, _TrailFeather) * lerp(1.0, radial * radial, _RoundParticle);
                return half4(input.color.rgb * lighting + emission, alpha);
            }
            ENDHLSL
        }
    }
}
