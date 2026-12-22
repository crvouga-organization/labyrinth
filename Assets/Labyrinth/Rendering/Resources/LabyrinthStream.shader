Shader "Labyrinth/Stream"
{
    // Brooks, pools and the mill race. The sheet and its current come from
    // the survey. The sea draws itself.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-90" }
        Pass
        {
            Name "Stream"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex StreamVertex
            #pragma fragment StreamFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "LabyrinthFrame.hlsl"
            #include "LabyrinthSurf.hlsl"

            struct StreamVertexIn
            {
                float4 position : POSITION;
                float3 normal : NORMAL;
                float4 tint : COLOR;        // signed depth in red
                float4 flow : TEXCOORD0;    // current along x and z, exposure, energy lost at a drop
            };

            struct StreamVaryings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                float4 flow : TEXCOORD1;    // m/s, drop, depth
            };

            StreamVaryings StreamVertex(StreamVertexIn v)
            {
                StreamVaryings o;
                o.world = TransformObjectToWorld(v.position.xyz);
                bool mapped = v.flow.x > 0;
                float2 current = mapped ? (round(v.flow.xy * 255) - 128) * .025 : 0;
                o.flow = float4(current, v.flow.w, mapped ? (round(v.tint.r * 255) - 128) / 64 : 1);
                // The open sea is another surface.
                float marine = o.world.y < _LabHaze.w + .03 ? 1 : 0;
                o.world.y -= marine * 6;
                o.clip = TransformWorldToHClip(o.world);
                return o;
            }

            // Ripples carried by the current, faded over before they stretch.
            float3 Carried(float2 p, float2 v, float seconds, float2 dx, float2 dy, float rate)
            {
                float speed = length(v);
                float2 along = speed > .02 ? v / speed : float2(.8, .6);
                float2x2 turn = float2x2(along.x, along.y, -along.y, along.x);
                float2 q = mul(turn, p), ex = mul(turn, dx), ey = mul(turn, dy);
                // Long in the direction of travel.
                float2 grain = float2(.55, 1) * rate;
                float beat = seconds * .62 + Hash12(floor(p * .13)) * 0;
                float3 sum = 0;
                for (int k = 0; k < 2; k++)
                {
                    float age = frac(beat + .5 * k), weight = 1 - abs(2 * age - 1);
                    float2 at = (q - float2(speed * (age - .5) / .62, 0)) * grain + float2(.37 * k + .173 * floor(beat + .5 * k), .61 * k);
                    float4 t = SAMPLE_TEXTURE2D_GRAD(_LabRipple, sampler_LabRipple, at, ex * grain, ey * grain);
                    sum += float3(t.rg - .5, t.b) * weight;
                }
                sum.xy = mul(sum.xy, turn);
                return sum;
            }

            half4 StreamFragment(StreamVaryings i) : SV_Target
            {
                float3 eye = _WorldSpaceCameraPos - i.world;
                float away = length(eye);
                eye /= max(1e-3, away);
                float2 p = i.world.xz, dx = ddx(p), dy = ddy(p), v = i.flow.xy;
                float speed = length(v), drop = i.flow.z, deep = i.flow.w;
                float3 a = Carried(p, v, _LabWind.w, dx, dy, .42), b = Carried(p + 3.7, v * 1.25, _LabWind.w * 1.13 + .3, dx, dy, 1.35);
                float push = .20 + .9 * saturate(speed * 1.3) + 1.6 * drop;
                float2 slope = (a.xy * .9 + b.xy * .7) * push * saturate(.3 + deep * 6);
                slope -= v * (.10 * drop);
                float3 n = normalize(float3(-slope.x, 1, -slope.y));
                half shade = KeyShade(i.world, float3(0, 1, 0));
                float nv = max(.03, dot(n, eye));
                float fresnel = .02 + .98 * pow(1 - nv, 5);
                float3 back = reflect(-eye, n);
                back.y = abs(back.y) + .02;
                // Banks and crowns stand in most of what a brook reflects.
                half3 bank = AmbientLight(float3(0, 1, 0), 1) * half3(.050, .068, .034);
                half3 seen = lerp(bank, Dome(normalize(back), 2.2), smoothstep(.12, .62, back.y)) * fresnel;
                float3 h = normalize(_LabSun.xyz + eye);
                float nh = saturate(dot(n, h));
                const float a2 = .0022;
                float d = nh * nh * (a2 - 1) + 1;
                seen += _LabKey.rgb * shade * min(60, a2 / (d * d) * .25 * (.02 + .98 * pow(1 - saturate(dot(h, eye)), 5)) / max(.12, nv));
                float look = max(0, deep) / max(.28, eye.y);
                float veil = 1 - exp(-look * .75);
                half3 fall = AmbientLight(float3(0, 1, 0), 1) + _LabKey.rgb * shade * saturate(_LabSun.y);
                seen += half3(.020, .030, .014) * fall * veil * (1 - fresnel);
                float cover = 1 - (1 - fresnel) * (1 - veil * .8);
                float web = b.z * .6 + a.z * .4;
                // White water breaks along the crests of the current. More of it
                // where the bed drops, a little where it runs thin over stones.
                float broken = saturate(drop * .62 + (speed - 1.3) * .22);
                float froth = smoothstep(1.06 - .62 * broken, 1.30 - .56 * broken, web + .34) * saturate(broken * 5);
                froth = max(froth, .45 * smoothstep(.52, .74, web) * saturate(speed * .7) * smoothstep(.12, .02, deep));
                half3 white = half3(.80, .84, .84) * (_LabKey.rgb * shade * .8 + AmbientLight(n, .9));
                seen = lerp(seen, white, froth);
                cover = lerp(cover, 1, froth);
                seen += LampLight(i.world, i.clip, n, .06);
                half3 color = Through(seen / max(.02, cover), i.world);
                cover *= smoothstep(-.004, .035, deep);
                return half4(Develop(color) * cover, cover);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
