#define CBUFFER_START(n) cbuffer n {
#define CBUFFER_END };
#define TEXTURE2D(n) Texture2D n
#define TEXTURE2D_ARRAY(n) Texture2DArray n
#define TEXTURE2D_FLOAT(n) Texture2D n
#define LOAD_TEXTURE2D(t,u) t.Load(int3(u,0))
#define SAMPLER(n) SamplerState n
#define SAMPLE_TEXTURE2D(t,s,u) t.Sample(s,u)
#define SAMPLE_TEXTURE2D_LOD(t,s,u,l) t.SampleLevel(s,u,l)
#define SAMPLE_TEXTURE2D_ARRAY_GRAD(t,s,u,l,x,y) t.SampleGrad(s,float3(u,l),x,y)
#define SAMPLE_TEXTURE2D_ARRAY_LOD(t,s,u,l,m) t.SampleLevel(s,float3(u,l),m)
#define UNITY_VERTEX_INPUT_INSTANCE_ID
#define UNITY_SETUP_INSTANCE_ID(s)
#define UNITY_TRANSFER_INSTANCE_ID(s,t)
#define UNITY_NEAR_CLIP_VALUE (0)
#define UNITY_REVERSED_Z 0
#define USE_CLUSTER_LIGHT_LOOP 0
struct Light {float3 direction; float3 color; float distanceAttenuation; float shadowAttenuation; };
struct InputData { float3 positionWS; float3 normalWS; float3 viewDirectionWS; float2 normalizedScreenSpaceUV; };
cbuffer UnityProxy {
 float4x4 mvp;
 float3 _WorldSpaceCameraPos;
 Light fakeLight; float4x4 shadowMvp;
};
float3 TransformObjectToWorld(float3 p){ return p; }
float3 TransformObjectToWorldNormal(float3 n){ return normalize(n); }
float3 TransformObjectToWorldDir(float3 p, bool b){ return p; }
float3 TransformWorldToObjectDir(float3 p, bool b){ return p; }
float4 TransformWorldToHClip(float3 p){return mul(mvp, float4(p,1));}
float4 TransformObjectToHClip(float3 p){return mul(mvp, float4(p,1));}
float3 SRGBToLinear(float3 c){return pow((c+0.055)/1.055,2.4);}
float3 SafeNormalize(float3 p){return normalize(p);}
float4 ComputeScreenPos(float4 p){return p;}
Texture2D<float> _DepthMap;
SamplerComparisonState sampler_DepthMap;
float4 TransformWorldToShadowCoord(float3 p){return mul(shadowMvp,float4(p,1))*.5+.5;}
Light GetMainLight(float4 v){
 Light sun=fakeLight;
 float a=_DepthMap.SampleCmpLevelZero(sampler_DepthMap,v.xy,v.z-.000086);
 float b=_DepthMap.SampleCmpLevelZero(sampler_DepthMap,v.xy+float2(0, .0004),v.z-.000086);
 float c=_DepthMap.SampleCmpLevelZero(sampler_DepthMap,v.xy+float2(.0004, 0),v.z-.000086);
 float d=_DepthMap.SampleCmpLevelZero(sampler_DepthMap,v.xy+float2(.0004, .0004),v.z-.000086);
 sun.shadowAttenuation=lerp(.09+.2275*(a+b+c+d),1.0,smoothstep(.435,.48,max(abs(v.x-.5),abs(v.y-.5))));
 return sun;
}
float GetMainLightShadowFade(float3 p){return smoothstep(41,64,length(p-_WorldSpaceCameraPos));}
float3 ApplyShadowBias(float3 p,float3 n,float3 light){return p + n * dot(n, light)*.001;}
float2 GetNormalizedScreenSpaceUV(float4 screen){return screen.xy;}
cbuffer StudyLamps { float4 lampPositions[4]; float4 lampColors[4]; };
uint GetAdditionalLightsCount(){return 4u;}
Light GetAdditionalLight(uint i,float3 p){
 Light l;
 float3 d=lampPositions[i].xyz-p;
 float squared=max(.01,dot(d,d));
 float fall=saturate(1-(squared*lampPositions[i].w)*(squared*lampPositions[i].w));
 l.direction=d*rsqrt(squared);
 l.distanceAttenuation=fall*fall/squared;
 l.shadowAttenuation=1;
 l.color=lampColors[i].rgb;
 return l;
}
#define LIGHT_LOOP_BEGIN(count) for(uint lightIndex=0; lightIndex<count; ++lightIndex) {
#define LIGHT_LOOP_END }
