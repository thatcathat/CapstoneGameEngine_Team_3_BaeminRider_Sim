Shader "DeliveryRider/Street Lamp Beam"
{
    Properties
    {
        [HDR] _BeamColor("Warm beam tint and opacity", Color) = (1,.83,.60,.26)
        _Density("Air light density", Range(.01,1)) = .55
        _MaxDistance("Visible distance", Float) = 32
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "SoftCone"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            ZTest Always
            Cull Front
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "CurvedWorld.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _BeamColor;
                float _Density;
                float _MaxDistance;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionOS:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input,output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionOS=input.positionOS.xyz;
                output.positionCS=TransformObjectToHClip(CurvedWorldBendObject(input.positionOS.xyz));
                return output;
            }
            float3 Unbend(float3 world)
            {
                world.y+=CurvedWorldDrop(world);
                return world;
            }
            bool ConeInterval(float3 origin,float3 direction,out float entry,out float exit)
            {
                entry=0;exit=10000;
                if(abs(direction.z)<1e-6) { if(origin.z<0||origin.z>1)return false; }
                else
                {
                    float a=-origin.z/direction.z,b=(1-origin.z)/direction.z;
                    entry=max(0,min(a,b));exit=max(a,b);
                }
                const float tip=.012;
                const float slope=.988;
                float radius=tip+slope*origin.z;
                float a=dot(direction.xy,direction.xy)-slope*slope*direction.z*direction.z;
                float b=2*(dot(origin.xy,direction.xy)-radius*slope*direction.z);
                float c=dot(origin.xy,origin.xy)-radius*radius;
                if(abs(a)<1e-6)
                {
                    if(abs(b)<1e-6) { if(c>0)return false; }
                    else if(b>0)exit=min(exit,-c/b);
                    else entry=max(entry,-c/b);
                }
                else
                {
                    float discriminant=b*b-4*a*c;
                    if(discriminant<0) { if(a>0)return false; }
                    else
                    {
                        float root=sqrt(max(0,discriminant));
                        float r0=(-b-root)/(2*a),r1=(-b+root)/(2*a);
                        float nearRoot=min(r0,r1),farRoot=max(r0,r1);
                        if(a>0) { entry=max(entry,nearRoot);exit=min(exit,farRoot); }
                        else if(entry<=nearRoot+1e-5)exit=min(exit,nearRoot);
                        else entry=max(entry,farRoot);
                    }
                }
                return exit>entry;
            }
            half4 Frag(Varyings input):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv=GetNormalizedScreenSpaceUV(input.positionCS);
                float3 eye=GetCameraPositionWS();
                if(unity_OrthoParams.w>.5)
                {
                    #if UNITY_REVERSED_Z
                        float nearDepth=1;
                    #else
                        float nearDepth=UNITY_NEAR_CLIP_VALUE;
                    #endif
                    eye=ComputeWorldSpacePosition(uv,nearDepth,UNITY_MATRIX_I_VP);
                }
                float3 origin=TransformWorldToObject(Unbend(eye));
                float3 delta=input.positionOS-origin;
                float farSurface=length(delta);
                float3 direction=delta/max(farSurface,1e-5);
                float entry,exit;
                if(!ConeInterval(origin,direction,entry,exit))return 0;
                exit=min(exit,farSurface);
                float depth=SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    bool hasSurface=depth>1e-5;
                #else
                    bool hasSurface=depth<.99999;
                #endif
                if(hasSurface)
                {
                #if !UNITY_REVERSED_Z
                    depth=lerp(UNITY_NEAR_CLIP_VALUE,1,depth);
                #endif
                float3 sceneWorld=ComputeWorldSpacePosition(uv,depth,UNITY_MATRIX_I_VP);
                float3 sceneObject=TransformWorldToObject(Unbend(sceneWorld));
                float depthEnd=dot(sceneObject-origin,direction);
                exit=min(exit,depthEnd);
                }
                if(exit<=entry)return 0;
                float density=0;
                [unroll] for(int i=0;i<6;i++)
                {
                    float t=lerp(entry,exit,(i+.5)/6.0);
                    float3 p=origin+direction*t;
                    float radial=length(p.xy)/max(.012,lerp(.012,1,p.z));
                    float feather=1-smoothstep(.55,1,radial);
                    float ends=smoothstep(0,.07,p.z)*(1-smoothstep(.76,1,p.z));
                    density+=feather*ends*(1-.25*p.z);
                }
                float worldStep=length(mul((float3x3)unity_ObjectToWorld,direction));
                float optical=(exit-entry)*worldStep*density/6.0;
                float3 centre=TransformObjectToWorld(float3(0,0,.5));
                float fade=1-smoothstep(_MaxDistance*.78,_MaxDistance,distance(GetCameraPositionWS(),centre));
                float alpha=(1-exp(-optical*_Density))*_BeamColor.a*fade;
                return half4(_BeamColor.rgb,alpha);
            }
            ENDHLSL
        }
    }
}

