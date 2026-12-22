// Stands in for Unity's own includes when the game's shaders are translated
// for the offline viewer. Only what the shaders use.
#define LABYRINTH_STUDIO 1
#define FRAME_START cbuffer Frame {
#define FRAME_END };
#define TEXTURE2D(n) Texture2D n
#define TEXTURE3D(n) Texture3D n
#define TEXTURE2D_ARRAY(n) Texture2DArray n
#define SAMPLER(n) SamplerState n
#define LOAD_TEXTURE2D(t,p) t.Load(int3(p,0))
// A clip holds a sheet of bones for every picture, one under the other: rows a sheet, first second, pictures a second.
#define PEOPLE_ROW(row) ((row) + (int)(clamp((_LabWind.w - peopleReel.y) * peopleReel.z + .5, 0, peopleReel.w)) * (int)peopleReel.x)
#define PEOPLE_SHEET cbuffer People { float4 peopleReel; }; Texture2D<float4> _Bones;
#define SAMPLE_TEXTURE2D(t,s,u) t.Sample(s,u)
#define SAMPLE_TEXTURE2D_LOD(t,s,u,l) t.SampleLevel(s,u,l)
#define SAMPLE_TEXTURE2D_GRAD(t,s,u,x,y) t.SampleGrad(s,u,x,y)
#define SAMPLE_TEXTURE3D_LOD(t,s,u,l) t.SampleLevel(s,u,l)
#define SAMPLE_TEXTURE2D_ARRAY(t,s,u,l) t.Sample(s,float3(u,l))
#define SAMPLE_TEXTURE2D_ARRAY_BIAS(t,s,u,l,b) t.SampleBias(s,float3(u,l),b)
#define SAMPLE_TEXTURE2D_ARRAY_GRAD(t,s,u,l,x,y) t.SampleGrad(s,float3(u,l),x,y)
#define SAMPLE_TEXTURE2D_ARRAY_LOD(t,s,u,l,m) t.SampleLevel(s,float3(u,l),m)
#define UNITY_NEAR_CLIP_VALUE (-1)
#define UNITY_REVERSED_Z 0
#define CBUFFER_START(n) cbuffer n {
#define CBUFFER_END };
#define UNITY_VERTEX_INPUT_INSTANCE_ID float4 place : TEXCOORD6; float4 turn : TEXCOORD7;
#define UNITY_SETUP_INSTANCE_ID(v) studioPlace = v.place; studioTurn = v.turn
#define UNITY_TRANSFER_INSTANCE_ID(s,t)
static float4 studioPlace = float4(0, 0, 0, 1), studioTurn = float4(0, 1, 0, 0);
struct Light { float3 direction; float3 color; float distanceAttenuation; float shadowAttenuation; };
struct InputData { float3 positionWS; float3 normalWS; float3 viewDirectionWS; float2 normalizedScreenSpaceUV; };
cbuffer View
{
    float4x4 viewProjection;
    float4x4 shadowProjection[3];
    float4 viewEye;
    float4 cascadeReach;   // metres from the eye covered by each cascade, texel of the atlas
    float4 lamps[64];     // position, one over range squared
};
#define _WorldSpaceCameraPos viewEye.xyz
float3 Placed(float3 p) { p *= studioPlace.w; return float3(p.x * studioTurn.y + p.z * studioTurn.x, p.y, p.z * studioTurn.y - p.x * studioTurn.x); }
float3 TransformObjectToWorld(float3 p) { return Placed(p) + studioPlace.xyz; }
float3 TransformObjectToWorldNormal(float3 n) { return normalize(Placed(n)); }
float3 TransformObjectToWorldDir(float3 p, bool b) { return p; }
float3 TransformWorldToObjectDir(float3 p, bool b) { return p; }
float4 TransformWorldToHClip(float3 p) { return mul(viewProjection, float4(p, 1)); }
#define UNITY_MATRIX_VP viewProjection
float4 TransformObjectToHClip(float3 p) { return mul(viewProjection, float4(p + viewEye.xyz * viewEye.w, 1)); }
float3 SRGBToLinear(float3 c) { return pow((c + .055) / 1.055, 2.4); }
float3 SafeNormalize(float3 p) { return p * rsqrt(max(1e-20, dot(p, p))); }
// What casts a shadow shrinks by its share of a texel, as in the game: a light's bias of
// .035 and .34 from DistrictView, over a soft filter of 2.5 texels, in the pipeline's older way
// of the two, which lifts shadows further off their owners. The frame knows where the light is.
#define ApplyShadowBias(p, n, light) Shrunk(p, n, _LabSun.xyz)
float3 Shrunk(float3 p, float3 n, float3 light)
{
    float texel = 4 * cascadeReach.w / length(viewProjection[0].xyz) * 2.5;
    return p - light * (.035 * texel) - n * (.34 * texel * (1 - saturate(dot(light, n))));
}
float4 TransformWorldToShadowCoord(float3 p) { return float4(p, 1); }
Texture2D<float> _DepthMap;
SamplerComparisonState sampler_DepthMap;
float4 ComputeScreenPos(float4 p) { return p; }
#define _MainLightShadowmapSize float4(cascadeReach.ww, 1 / cascadeReach.ww)
#define _MainLightShadowParams float4(1, 2, 0, 0)
bool MainLightShadowsAvailable() { return true; }
// Three cascades in one atlas. A depth of 0 means beyond the map.
float3 ShadowPlace(float3 p, out half cascade)
{
    float reach = length(p - viewEye.xyz);
    int k = reach < cascadeReach.x ? 0 : reach < cascadeReach.y ? 1 : 2;
    cascade = k;
    float4 c = mul(shadowProjection[k], float4(p, 1));
    float2 uv = c.xy * .5 + .5;
    return float3(uv * .5 + float2(k == 1 ? .5 : 0, k == 2 ? .5 : 0), any(abs(uv - .5) > .496) ? 0 : c.z * .5 + .5);
}
half ShadowTap(float2 at, float z) { return _DepthMap.SampleCmpLevelZero(sampler_DepthMap, at, z); }
float GetMainLightShadowFade(float3 p) { return smoothstep(cascadeReach.z * .82, cascadeReach.z * .98, length(p - viewEye.xyz)); }
float2 GetNormalizedScreenSpaceUV(float4 screen) { return screen.xy; }
uint GetAdditionalLightsCount() { return (uint)lamps[1].w; }   // those that are lit
Light GetAdditionalLight(uint i, float3 p)
{
    Light l;
    float4 at = lamps[2 * i];
    float3 d = at.xyz - p;
    float squared = max(.01, dot(d, d)), fall = saturate(1 - (squared * at.w) * (squared * at.w));
    l.direction = d * rsqrt(squared);
    l.distanceAttenuation = fall * fall / squared;
    l.shadowAttenuation = 1;
    l.color = lamps[2 * i + 1].rgb;
    return l;
}
#define LIGHT_LOOP_BEGIN(count) for (uint lightIndex = 0; lightIndex < count; ++lightIndex) {
#define LIGHT_LOOP_END }
