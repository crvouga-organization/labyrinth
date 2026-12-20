#ifndef LABYRINTH_WATER_INCLUDED
#define LABYRINTH_WATER_INCLUDED

// Slice 7 stores two slopes, height and a breakup field. Swell already
// moves the mesh. Filtering the optical slopes separately avoids drawing
// the large offshore triangles into the reflection. Crest and foam keep
// the height and breakup of the two trains, in opposite channel order.
float2 WaterSlope(float3 p, float4 motion, float fetch, float drop, float footprint,
                  out float2 crest, out float2 foam)
{
    float2 dir = motion.xy;
    float2x2 wind = float2x2(dir.x, dir.y, -dir.y, dir.x);
    float2 uv = mul(wind, p.xz);
    float2 current = motion.zw;
    const float cutoff = .01 * .01; // WaterFlow tests squared speed.
    float speed2 = dot(current, current);
    bool running = speed2 > cutoff;
    float2 large, fine, velocity = 0;
    float weight = 0, gust = 0;
    float rate = running ? .64 : .054;
    float grain = running ? .95 : .362;
    if (running)
    {
        // The local clock varies across the channel. Along a drifting
        // crest it advances at 1/period + dot(velocity, stagger). Correct
        // for that rate before sampling. Reset each field at zero weight.
        velocity = mul(wind, current);
        const float2 stagger = float2(.076, .041);
        const float rateHz = 1.0 / 1.28;
        float phase = _Weather.w * rateHz + dot(uv, stagger);
        float2 drift = velocity / (rateHz + dot(velocity, stagger));
        float2 clocks = phase + float2(0, .5);
        float2 age = frac(clocks) - .5;
        // Advance by odd texel counts when each field disappears.
        // Both shifts have low correlation on the 256² ripple tile.
        // A passing foam patch no longer comes back every 1.28 s.
        float4 shift = frac(floor(clocks).xxyy * (float4(57, 43, 83, -23) / 256));
        large = (uv - drift * age.x) * rate + shift.xy;
        fine = FoldField(uv - drift * age.y) * grain + shift.zw;
        weight = smoothstep(0, .5, abs(age.x));
    }
    else
    {
        // Long wind trains cross the shorter ripples. Their phase speeds
        // depend on wavelength. Little of the long train reaches a pool.
        // Use the same moving pressure front as Conditions.GustAt.
        float crosswind = sin(-.52 * p.z + .71 * _Weather.w);
        float pulse = sin(dot(p.xz, float2(.78, -.38)) - 3.2 * _Weather.w + .9 * crosswind);
        gust = saturate(length(_Weather.xy) * (.125 + .04125 * pulse));
        large = uv * rate + float2(.025 * pulse, .057 * crosswind) - float2(.102, .008) * _Weather.w;
        fine = FoldField(uv) * grain - float2(.144, -.049) * _Weather.w;
    }
    // The district already measures the pixel across both axes in
    // metres. Filter each 256² field over half that span. Keep mip
    // selection independent of the phase resets in a running channel.
    // Keep both slope reads and the gravel read below in float. Some
    // mobile translations lower the coordinates with the sample result.
    // At island distances a half step can span many source texels.
    float span = 128 * footprint;
    float4 a = SAMPLE_TEXTURE2D_ARRAY_LOD(_Glazes, sampler_Glazes, large, 7.0, log2(max(1, span * rate))) - .5;
    fine += a.ba * (running ? 0 : .177 * fetch);
    float4 b = SAMPLE_TEXTURE2D_ARRAY_LOD(_Glazes, sampler_Glazes, fine, 7.0, log2(max(1, span * grain))) - .5;
    float2 shortSlope = mul(b.rg, float2x2(.8, .6, -.6, .8));
    float2 slope;
    if (running)
    {
        // Two independent fields lose variance in the crossfade.
        float gain = 1 + 1.35 * weight * (1 - weight);
        slope = lerp(a.rg, shortSlope, weight) * gain * (.075 + .68 * drop + .17 * _Weather.z);
        // The downstream fall tips the mean face with the current.
        slope -= velocity * (.088 * drop);
        crest = lerp(a.ba, b.ba, weight) * gain;
        foam = crest.yx;
    }
    else
    {
        slope = a.rg * ((.13 + .49 * gust) * fetch * fetch);
        slope += shortSlope * ((.147 + .59 * gust) * fetch + .245 * _Weather.z);
        crest = a.ba;
        foam = b.ab;
    }
    // Only interpolation gives a speed between zero and the first
    // 0.025 m/s code. Taper the unrelated wind and drift phases to
    // meet at the survey cutoff. Rain still lands on slack water.
    const float first = .025 * .025;
    float span2 = running ? first - cutoff : cutoff;
    float response = smoothstep(0, span2, abs(speed2 - cutoff));
    slope *= response;
    crest *= response;
    foam *= response;
    return mul(slope, wind);
}

// A falling drop sets up a travelling crest and trough. Stagger the
// impacts in world space. Both the envelope and slope die before reset.
float2 RainRing(float2 p)
{
    float2 cell = p * 3.46;
    cell.x += .412 * floor(cell.y);
    float seed = CellSeed(floor(cell));
    float time = _Weather.w * 2.66 + seed;
    float age = frac(time);
    float2 offset = frac(seed * float2(13, 51) + floor(time) * float2(.37, .73)) - .5;
    float force = saturate(2.65 * _Weather.z - 2.12 * frac(seed + .645 * floor(time)));
    float2 q = frac(cell) - .5 - .465 * offset;
    float r = length(q);
    float wave = (r - age * .218) * 22;
    float profile = wave * saturate(1 - wave * wave);
    return q * (profile * age * (1 - age) * force / max(.02, r));
}

// The fitted map stores the dry banks in quarter metres. Estimate
// where the reflected ray meets relief, near the bank in shallow
// water and further out for the hills across deeper water.
half3 WaterView(float3 p, float3 ray, float rough, float viewY, float depth)
{
    float rise = max(.018 + .035 * rough, abs(ray.y));
    half3 sky = Vault(rise, dot(ray, _SkySun.xyz));
    // Near normal incidence the broad sky term suffices. Resolve
    // its structure as the reflected share grows towards grazing.
    if (viewY >= .59) return sky;
    half4 field = SAMPLE_TEXTURE2D_LOD(_Clouds, sampler_Clouds, CloudUV(p, ray), 1.5 + 2.4 * rough);
    half cover = CloudCover(field.r) * smoothstep(.025, .18, rise);
    half3 cloud = lerp(half3(.016, .032, .052), half3(.92, .946, .97), _SkySun.w);
    cloud *= 1.44 - .78 * field.g - .62 * _Weather.z;
    half3 vault = sky;
    sky = lerp(sky, cloud, cover * .83);

    float span = smoothstep(.21, 1.79, depth);
    float reach = min(16 + 72 * span, (1.38 + 4.7 * span) / (rise + .035));
    float2 uv = (p.xz + ray.xz * reach) * _CoastMap.xy + _CoastMap.zw;
    half4 bank = SAMPLE_TEXTURE2D_LOD(_Coast, sampler_Coast, uv, 0);
    float height = bank.a * 63.75 - (p.y - _Air.w) - reach * rise;
    half hit = smoothstep(-.25 - .51 * span, 1.04 + 1.76 * span, height);
    half3 coast = bank.rgb * bank.rgb * (.08 + .62 * _SkySun.w) * (1 - .41 * _Weather.z);
    sky = lerp(sky, coast + sky * (.067 + .082 * span), hit);
    return lerp(vault, sky, saturate(5.6 * (.59 - viewY)));
}

half3 WaterLamps(float3 world, float4 screen, float3 n, float3 eye, float3 ray)
{
    half3 spill = 0;
    #if defined(_ADDITIONAL_LIGHTS) || defined(_ADDITIONAL_LIGHTS_VERTEX) || USE_CLUSTER_LIGHT_LOOP
        InputData inputData = (InputData)0;
        inputData.positionWS = world;
        inputData.normalWS = n;
        inputData.viewDirectionWS = eye;
        inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(screen);
        uint count = GetAdditionalLightsCount();
        LIGHT_LOOP_BEGIN(count)
            Light lamp = GetAdditionalLight(lightIndex, world);
            float lobe = 1 / (1 + 51 * max(0, 1 - dot(ray, lamp.direction)));
            half facing = saturate(dot(n, lamp.direction));
            spill += min(lamp.color * lamp.distanceAttenuation, 2.6) * facing * (.115 + 8 * lobe * lobe);
        LIGHT_LOOP_END
    #endif
    return spill;
}

half3 Water(DistrictVaryings i, float3 eye, Light sun, float direct, float footprint)
{
    float3 p = i.world;
    half fetch = i.albedo.a, drop = i.normal.x, impact = 1 - i.normal.y;
    float depth = i.normal.z;
    // Green retains a coarse return beyond the signed sounding. Legacy
    // corners use the sentinel 2 m, above the measured maximum of 127/64.
    float inland = smoothstep(.10, .91, p.y - _Air.w);
    float rootGreen = sqrt(i.albedo.g);
    float shoal = saturate((rootGreen - lerp(.301, .222, inland)) * lerp(2.45, 3.69, inland));
    if (depth > 1.993)
    {
        // Unlayered pages mix the sea palette 45% towards green 169
        // above sea level. Undo that mix before estimating depth.
        shoal = saturate((rootGreen - lerp(.301, .445, inland)) * lerp(2.45, 4.38, inland));
        depth = (1 - shoal) / (.73 * max(.05, shoal));
        // Raised legacy sheets lack a fetch survey. Use the middle
        // of WaterFlow's sheltered range for the optical ripples.
        fetch = 1 - .84 * inland;
    }

    float2 crest, foam;
    float2 slope = WaterSlope(p, i.local, fetch, drop, footprint, crest, foam);
    float rain = _Weather.z;
    // Resolve individual impacts only where a ring spans several
    // pixels and the drop has not already broken the surface.
    if (rain > .001 && footprint < .025 && drop < .44)
        slope += RainRing(p.xz) * ((.81 + 1.62 * rain) * saturate(1.4 - 56 * footprint - 3.2 * drop));
    float rough = saturate(footprint * 2.1 + .21 * rain + .2 * drop);
    slope *= 1 - .28 * rough;
    float3 n = normalize(float3(-slope.x, 1, -slope.y));
    float3 ray = reflect(-eye, n);

    float waterDepth = max(0, depth);
    half3 reflected = WaterView(p, ray, rough, eye.y, waterDepth);
    float contact = 1;
    float clearance = depth; // Preserve the signed bank through the foam test.
    float fines = saturate(inland * (.68 + .34 * drop) + .25 * rain);
    half3 volume = lerp(half3(.006, .045, .081), half3(.028, .055, .034), fines);
    volume += half3(.003, .076, .045) * (shoal * (1 - fines));
    half daylight = _SkySun.w * (1 - .48 * rain);
    half3 key = sun.color * direct;
    // Only the radiance reaching the sheet lights the water column.
    // A dark source switching direction at dusk must leave no flash.
    volume *= .073 + daylight * (.61 + .23 * key + .23 * crest.x);
    if (waterDepth < 1.55)
    {
        // A vertical sounding overestimates the path into a rising
        // bank. Limit the view offset to 30 cm per metre of depth to
        // avoid stretching the shore's gravel up a steep face.
        float2 bed = p.xz - waterDepth * (.30 * eye.xz + .42 * n.xz);
        // The bed loses more detail through the moving surface.
        // Resolve about 64% of the pixel span at 256 x .584 texels/m.
        float bedMip = log2(max(1, 96 * footprint));
        float4 grit = SAMPLE_TEXTURE2D_ARRAY_LOD(_Glazes, sampler_Glazes, bed * .584, 12, bedMip);
        half3 soil = lerp(half3(.185, .166, .107), half3(.095, .082, .046), fines);
        // Match the dark wet toe of the bank. Dissolve the last few
        // centimetres into the colour of individual grains.
        clearance += .136 * foam.y - .206 * (grit.g - .333);
        contact = smoothstep(.006, .16, clearance);
        soil *= max(.085, 3.14 * grit.rgb - .108);
        soil *= lerp(.148 + .74 * inland * (.36 + .64 * drop), 1, smoothstep(.005, .32, clearance));
        half focus = saturate(.19 + 2.3 * foam.y + .4 * crest.x);
        soil *= .063 + .30 * daylight + key * (.40 + .32 * focus);
        float path = waterDepth * (1.23 - .23 * saturate(eye.y) + .93 * fines);
        half t = exp2(-1.05 * path);
        half3 transmittance = half3(t * t * t, t * (.66 + .34 * t), t);
        volume = lerp(volume, soil, transmittance * (1 - smoothstep(.87, 1.55, waterDepth)));
    }

    float edge = 1 - clamp(dot(eye, n), .058 + .031 * rough, 1);
    float fresnel = .0204 + .9796 * edge * edge * edge * edge * edge;
    // A reflected ray pointing into a wave face picks up little sky.
    fresnel *= saturate(.77 + 2.9 * ray.y) * (1 - .19 * rough) * (.16 + .84 * contact);
    half3 water = lerp(volume, reflected, fresnel);
    float miss = max(0, 1 - dot(ray, sun.direction));
    float width = .00042 + .0021 * rough;
    float disk = width / (width + miss);
    float glitter = .119 / (1 + 44 * miss) + .0033 * disk * disk / width;
    water += glitter * key * ((1 - .85 * rain) * contact);

    // Froth at an exposed shallow crest, and separately where moving
    // water loses energy at a drop or strikes a fitted joint.
    half wash = 1 - smoothstep(.032, .257, clearance - .4 * crest.x - .18 * crest.y);
    half burst = smoothstep(.028, .268, foam.x + .51 * foam.y);
    half froth = wash * burst * saturate(1.5 * fetch - .45);
    half race = smoothstep(.128, .498, .32 * crest.x + 1.57 * crest.y + .37 * impact);
    froth = max(froth, race * (.39 * drop + .85 * impact)) * contact;
    half3 white = half3(.83, .91, .94) * (.046 + .39 * daylight + .36 * key);
    water = lerp(water * (1 - .43 * impact), white, saturate(froth));
    return water + WaterLamps(p, i.clip, n, eye, ray);
}
#endif
