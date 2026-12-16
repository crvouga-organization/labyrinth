uniform sampler2D hdr;
uniform vec2 pixel;
uniform float lod;
in vec2 uv;
out vec4 colour;
const vec3 weight = vec3(0.2126, 0.7152, 0.0722);
float luma(vec2 p) { return dot(textureLod(hdr, p, lod).rgb, weight); }

vec3 bloom(float level) {
    vec2 d = pixel * exp2(level - 1.6);
    vec3 average = textureLod(hdr, uv + d, lod + level).rgb
                 + textureLod(hdr, uv - d, lod + level).rgb
                 + textureLod(hdr, uv + vec2(-d.x, d.y), lod + level).rgb
                 + textureLod(hdr, uv + vec2(d.x, -d.y), lod + level).rgb;
    return max(average * 0.25 - 0.57, vec3(0));
}

void main() {
    vec3 scene = textureLod(hdr, uv, lod).rgb;
    float y = dot(scene, weight);
    float l = luma(uv - vec2(pixel.x, 0)), r = luma(uv + vec2(pixel.x, 0));
    float b = luma(uv - vec2(0, pixel.y)), t = luma(uv + vec2(0, pixel.y));
    vec2 normal = vec2(r - l, t - b);
    float contrast = length(normal);
    if (contrast > 0.095 * y + 0.016) {
        vec2 edge = pixel * vec2(normal.y, -normal.x) / contrast;
        vec3 smoothed = (textureLod(hdr, uv + 0.71 * edge, lod).rgb +
                         textureLod(hdr, uv - 0.71 * edge, lod).rgb) * 0.5;
        scene = mix(scene, smoothed, mix(0.59, 0.25, lod));
    }
    scene += 0.105 * bloom(2.0) + 0.115 * bloom(3.5) + 0.125 * bloom(5.0);
    float vignette = dot(uv - 0.5, uv - 0.5);
    vec3 x = scene * (1.02 - 0.36 * vignette);
    // Narkowicz's ACES fitted curve in linear RGB.
    vec3 mapped = clamp(x * (2.51 * x + 0.03) / (x * (2.43 * x + 0.59) + 0.14), 0.0, 1.0);
    float tone = dot(mapped, weight);
    mapped = mix(vec3(tone), mapped, 0.955);
    mapped += vec3(0.004, 0.008, 0.016) * (1.0 - smoothstep(0.0, 0.26, tone));
    mapped *= mix(vec3(1), vec3(1.018, 1.0, 0.955), smoothstep(0.66, 1.0, tone));
    vec3 srgb = max(1.055 * pow(max(mapped, vec3(0)), vec3(1.0 / 2.4)) - 0.055, vec3(0));
    float dither = fract(52.982 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));
    colour = vec4(srgb + (dither - 0.5) / 255.0, 1.0);
}
