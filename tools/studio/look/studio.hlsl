// Stands in for Unity's own includes when the game's shaders are translated
// for the offline viewer. Only what the shaders use.
#define LABYRINTH_STUDIO 1
#define FRAME_START cbuffer Frame {
#define FRAME_END };
#define TEXTURE2D(n) Texture2D n
#define TEXTURE3D(n) Texture3D n
#define TEXTURE2D_ARRAY(n) Texture2DArray n
#define SAMPLER(n) SamplerState n
#define SAMPLE_TEXTURE2D(t,s,u) t.Sample(s,u)
#define SAMPLE_TEXTURE2D_LOD(t,s,u,l) t.SampleLevel(s,u,l)
#define SAMPLE_TEXTURE2D_GRAD(t,s,u,x,y) t.SampleGrad(s,u,x,y)
#define SAMPLE_TEXTURE3D_LOD(t,s,u,l) t.SampleLevel(s,u,l)
#define SAMPLE_TEXTURE2D_ARRAY(t,s,u,l) t.Sample(s,float3(u,l))
#define SAMPLE_TEXTURE2D_ARRAY_GRAD(t,s,u,l,x,y) t.SampleGrad(s,float3(u,l),x,y)
#define SAMPLE_TEXTURE2D_ARRAY_LOD(t,s,u,l,m) t.SampleLevel(s,float3(u,l),m)
#define UNITY_NEAR_CLIP_VALUE (0)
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
    float4 lampAt[8];      // position, one over range squared
    float4 lampColor[8];
};
#define _WorldSpaceCameraPos viewEye.xyz
float3 Placed(float3 p) { p *= studioPlace.w; return float3(p.x * studioTurn.y + p.z * studioTurn.x, p.y, p.z * studioTurn.y - p.x * studioTurn.x); }
float3 TransformObjectToWorld(float3 p) { return Placed(p) + studioPlace.xyz; }
float3 TransformObjectToWorldNormal(float3 n) { return normalize(Placed(n)); }
float3 TransformObjectToWorldDir(float3 p, bool b) { return p; }
float3 TransformWorldToObjectDir(float3 p, bool b) { return p; }
float4 TransformWorldToHClip(float3 p) { return mul(viewProjection, float4(p, 1)); }
float4 TransformObjectToHClip(float3 p) { return mul(viewProjection, float4(p + viewEye.xyz * viewEye.w, 1)); }
float3 SRGBToLinear(float3 c) { return pow((c + .055) / 1.055, 2.4); }
float3 SafeNormalize(float3 p) { return p * rsqrt(max(1e-20, dot(p, p))); }
float3 ApplyShadowBias(float3 p, float3 n, float3 light) { return p; }
float4 TransformWorldToShadowCoord(float3 p) { return float4(p, 1); }
Texture2D<float> _DepthMap;
SamplerComparisonState sampler_DepthMap;
float4 ComputeScreenPos(float4 p) { return p; }
Light GetMainLight(float4 at)
{
    Light sun = (Light)0;
    sun.direction = _LabSun.xyz;
    sun.color = _LabKey.rgb;
    sun.distanceAttenuation = 1;
    float reach = length(at.xyz - viewEye.xyz);
    int k = reach < cascadeReach.x ? 0 : reach < cascadeReach.y ? 1 : 2;
    float4 c = mul(shadowProjection[k], float4(at.xyz, 1));
    float2 uv = c.xy * .5 + .5;
    if (any(abs(uv - .5) > .496)) { sun.shadowAttenuation = 1; return sun; }
    float2 corner = float2(k == 1 ? .5 : 0, k == 2 ? .5 : 0);
    // A 5 x 5 tent from nine hardware comparisons, as Unity's medium filter.
    float2 texel = cascadeReach.ww * 2, st = uv / texel - .5, base = floor(st), f = st - base;
    float sum = 0;
    for (int y = 0; y < 3; y++) for (int x = 0; x < 3; x++)
    {
        float2 w = float2(x == 0 ? 4 - 3 * f.x : x == 1 ? 7 : 1 + 3 * f.x, y == 0 ? 4 - 3 * f.y : y == 1 ? 7 : 1 + 3 * f.y);
        float2 o = float2(x == 0 ? (3 - 2 * f.x) / w.x - 2 : x == 1 ? (3 + f.x) / 7 : f.x / w.x + 2,
                          y == 0 ? (3 - 2 * f.y) / w.y - 2 : y == 1 ? (3 + f.y) / 7 : f.y / w.y + 2);
        float2 q = (base + .5 + o) * texel;
        sum += w.x * w.y * _DepthMap.SampleCmpLevelZero(sampler_DepthMap, clamp(q, .001, .999) * .5 + corner, c.z * .5 + .5);
    }
    sun.shadowAttenuation = sum / 144;
    return sun;
}
float GetMainLightShadowFade(float3 p) { return smoothstep(cascadeReach.z * .82, cascadeReach.z * .98, length(p - viewEye.xyz)); }
float2 GetNormalizedScreenSpaceUV(float4 screen) { return screen.xy; }
uint GetAdditionalLightsCount() { return (uint)lampColor[0].w; }   // those that are lit
Light GetAdditionalLight(uint i, float3 p)
{
    Light l;
    float3 d = lampAt[i].xyz - p;
    float squared = max(.01, dot(d, d)), fall = saturate(1 - (squared * lampAt[i].w) * (squared * lampAt[i].w));
    l.direction = d * rsqrt(squared);
    l.distanceAttenuation = fall * fall / squared;
    l.shadowAttenuation = 1;
    l.color = lampColor[i].rgb;
    return l;
}
#define LIGHT_LOOP_BEGIN(count) for (uint lightIndex = 0; lightIndex < count; ++lightIndex) {
#define LIGHT_LOOP_END }
