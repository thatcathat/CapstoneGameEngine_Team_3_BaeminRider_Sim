Shader "DeliveryRider/SunlitDust"
{
    Properties { [HDR] _Tint("Tint", Color) = (1,0.88,0.62,0.22) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "CurvedWorld.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; float3 positionWS:TEXCOORD1; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS=TransformObjectToWorld(CurvedWorldBendObject(input.positionOS.xyz));
                output.positionCS=TransformWorldToHClip(output.positionWS);
                output.uv=input.uv;output.color=input.color*_Tint;return output;
            }
            half4 Frag(Varyings input):SV_Target
            {
                float radius=length(input.uv*2.0-1.0);
                float soft=pow(saturate(1.0-radius),1.7);
                Light sun=GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float lit=lerp(0.08,1.0,sun.shadowAttenuation)*saturate(dot(sun.color,float3(.2126,.7152,.0722)));
                return half4(input.color.rgb,input.color.a*soft*lit);
            }
            ENDHLSL
        }
    }
}
