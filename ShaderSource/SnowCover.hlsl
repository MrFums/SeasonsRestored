// SeasonsRestored: snow on whatever faces the sky, laid over the filled G-buffer before the lights are drawn.
//
// Before it, the game's own water mask shader (Hidden/Water/Mask) draws the map's water into _SWWater: no snow on water.
// Pass 0 (CopyNormals): the G-buffer's normals into _SWNormals, so pass 1 can read them while it writes the target.
// Pass 1 (Cover):       snow blended into the G-buffer by hardware blending, alpha = how much snow lies there.
//
// The same file is compiled by build_bundle.py (SW_BUNDLE) and by the Unity editor through SnowCover.shader.

#ifdef SW_BUNDLE
// the engine's own constant buffers, at the places the engine fills them
cbuffer Params : register(b0)
{
    float4 _SWSnowColor    : packoffset(c0);
    float4 _SWSnowParams   : packoffset(c1); // x amount 0..1 (below 0: that much, in drifts with bare ground between), y/z the up-facing part of the normal where snow starts / is full, w height tolerance to the roof map (m)
    float4 _SWSnowParams2  : packoffset(c2); // x patches per metre, y how far snow evens the surface out (0 not, 1 to its surroundings' mean), z emission target's "nothing" (0 HDR, 1 LDR), w depth tolerance
    float3 _MapStart       : packoffset(c3);
    float  _ThermalVisionOn : packoffset(c3.w);
    float3 _MapScale       : packoffset(c4);
};
cbuffer UnityPerCamera : register(b1)
{
    float4 _ZBufferParams : packoffset(c7);
};
cbuffer UnityPerCameraRare : register(b2)
{
    float4x4 unity_CameraToWorld : packoffset(c18);
};
cbuffer UnityPerFrame : register(b3)
{
    float4x4 glstate_matrix_projection : packoffset(c5);
};
Texture2D _CameraGBufferTexture2 : register(t0);
Texture2D _CameraDepthTexture    : register(t0);
Texture2D _SWNormals             : register(t1);
Texture2D _WeatherDepthMap       : register(t2);
Texture2D _SWWater               : register(t3);
SamplerState sampler_WeatherDepthMap : register(s0);
#else
float4 _SWSnowColor, _SWSnowParams, _SWSnowParams2;
float3 _MapStart, _MapScale;
float _ThermalVisionOn;
Texture2D _CameraGBufferTexture2, _CameraDepthTexture, _SWNormals, _WeatherDepthMap, _SWWater;
SamplerState sampler_WeatherDepthMap;
#endif

struct Varyings
{
    float4 position : SV_Position;
    float2 clip     : TEXCOORD0;
};

// one triangle over the whole screen, made from the vertex number alone
Varyings Vert(uint id : SV_VertexID)
{
    Varyings o;
    o.clip = float2(id == 1 ? 3.0 : -1.0, id == 2 ? 3.0 : -1.0);
    o.position = float4(o.clip, 0.5, 1.0);
    return o;
}

float4 FragNormals(Varyings i) : SV_Target
{
    return _CameraGBufferTexture2.Load(int3(i.position.xy, 0));
}

float Hash(float2 p)
{
    float3 q = frac(p.xyx * float3(0.1031, 0.1030, 0.0973));
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

float ValueNoise(float2 p)
{
    float2 c = floor(p), f = p - c;
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(Hash(c), Hash(c + float2(1, 0)), f.x),
                lerp(Hash(c + float2(0, 1)), Hash(c + float2(1, 1)), f.x), f.y);
}

struct Targets
{
    float4 diffuse  : SV_Target0;
    float4 specular : SV_Target1;
    float4 normal   : SV_Target2;
    float4 emission : SV_Target3;
    float  depth    : SV_Depth;
};

// where in the world a point of the screen is; eye: how far ahead of the camera
float3 WorldAt(float2 clip, float depth, out float eye)
{
    eye = 1.0 / (_ZBufferParams.z * depth + _ZBufferParams.w);
    float2 ray = (clip + float2(glstate_matrix_projection._m02, glstate_matrix_projection._m12))
               / float2(glstate_matrix_projection._m00, glstate_matrix_projection._m11);
    return mul(unity_CameraToWorld, float4(ray * eye, eye, 1.0)).xyz;
}

// The step to the pixel beside this one, on the side where the same surface goes on. flat: 1 if the surface goes on
// straight there, 0 if it doesn't (blades and leaves a pixel or two wide), so that the step says nothing.
// Depth runs straight across the screen on a flat surface, however far off or slanted it is.
float3 Beside(int3 pixel, int2 way, float2 clip, float2 texel, float depth, float eye, float3 world, out float flat)
{
    float before = _CameraDepthTexture.Load(pixel - int3(way, 0)).r, after = _CameraDepthTexture.Load(pixel + int3(way, 0)).r;
    float side = abs(after - depth) < abs(before - depth) ? 1.0 : -1.0;
    float one = side > 0.0 ? after : before;
    float two = _CameraDepthTexture.Load(pixel + int3(way, 0) * (int)(side * 2.0)).r;
    float slack = abs(one - depth) * 0.5 + depth * (0.004 / eye + 0.0004);
    flat = 1.0 - smoothstep(1.0, 3.0, abs(two + depth - 2.0 * one) / slack);
    float there;
    return (WorldAt(clip + texel * way * side, one, there) - world) * side;
}

// noise of so many cells per metre, faded to its middle before a pixel covers half a cell: past that it can only
// shimmer, or draw lines across a hill
float Grain(float2 p, float cells, float2 shift, float wide)
{
    float seen = saturate(2.0 - wide * cells * 4.0);
    return seen > 0.0 ? lerp(0.5, ValueNoise(p * cells + shift), seen) : 0.5;
}

// the mean direction of the same surface around a pixel, so many pixels wide
float3 Around(int3 pixel, float3 n, float depth, float reach)
{
    float3 sum = n;
    for (int k = 0; k < 8; k++)
    {
        float2 way;
        sincos(k * 0.7853982, way.y, way.x);
        int3 there = pixel + int3(round(way * reach * (k % 2 == 0 ? 1.0 : 0.5)), 0);
        float3 m = _SWNormals.Load(there).xyz * 2.0 - 1.0;
        float same = abs(_CameraDepthTexture.Load(there).r - depth) < depth * 0.1 ? 1.0 : 0.0;
        sum += m * same * saturate(dot(m, n) * 2.0 - 0.8);
    }
    return normalize(sum);
}

Targets FragCover(Varyings i)
{
    int3 pixel = int3(i.position.xy, 0);
    float2 texel = float2(ddx(i.clip.x), ddy(i.clip.y));
    float depth = _CameraDepthTexture.Load(pixel).r;
    float4 packed = _SWNormals.Load(pixel);
    float kind = floor(packed.w * 3.0 + 0.5);

    // no snow on the sky, on the surfaces the game's rain leaves dry too (normal target's alpha 1/3 and 2/3), and
    // none at all while the game hasn't said where its roof map lies
    if (depth <= 0.0 || kind == 1.0 || kind == 2.0 || _MapScale.y <= 0.0)
        discard;

    // nor on water, right up to where its surface ends: the game's own winters cut it off there too
    if (_SWWater.Load(pixel).r > 0.0)
        discard;

    float3 n = normalize(packed.xyz * 2.0 - 1.0);
    float slope = smoothstep(_SWSnowParams.y, _SWSnowParams.z, n.y);
    if (slope <= 0.0)
        discard;

    // where in the world this pixel is
    float eye;
    float3 world = WorldAt(i.clip, depth, eye);

    // How the surface really lies, from its depth. Trees, bushes, stumps and grass are lit as if all of it faced up, and
    // would turn into white blobs: what hangs or stands gets a dusting, what lies flat is covered. The same at any
    // distance, so nothing changes as you walk up to it.
    float flatX, flatY;
    float3 right = Beside(pixel, int2(1, 0), i.clip, texel, depth, eye, world, flatX);
    float3 down = Beside(pixel, int2(0, 1), i.clip, texel, depth, eye, world, flatY);
    float3 lies = cross(down, right);
    float level = abs(lies.y) / max(length(lies), 1e-12);
    float known = flatX * flatY;
    float dusting = lerp(0.5, lerp(0.35, 1.0, smoothstep(0.35, 0.75, level)), known);

    // open to the sky? The game keeps the height of the map's roofs from above (0..1 over the map's box)
    float3 onMap = (world - _MapStart) * _MapScale;
    // on a slope the map's points lie higher and lower than this one: more play, or it draws steps
    float steep = sqrt(saturate(1.0 - n.y * n.y)) / max(n.y, 0.3);
    float perMetre = 1.0 / max((_SWSnowParams.w + 0.7 * steep) * _MapScale.y, 1e-6);
    float turn = Hash(i.position.xy) * 6.2831853;
    float2 a, b;
    sincos(turn, a.y, a.x);
    a *= 0.45 * _MapScale.xz;
    b = float2(-a.y, a.x);
    float4 roof;
    roof.x = _WeatherDepthMap.SampleLevel(sampler_WeatherDepthMap, onMap.xz + a, 0).r;
    roof.y = _WeatherDepthMap.SampleLevel(sampler_WeatherDepthMap, onMap.xz - a, 0).r;
    roof.z = _WeatherDepthMap.SampleLevel(sampler_WeatherDepthMap, onMap.xz + b, 0).r;
    roof.w = _WeatherDepthMap.SampleLevel(sampler_WeatherDepthMap, onMap.xz - b, 0).r;
    float open = dot(saturate((onMap.yyyy - roof) * perMetre + 1.0), 0.25);
    // past the map's box there are no roofs to know of
    if (any(onMap.xz < 0.0) || any(onMap.xz > 1.0))
        open = 1.0;
    if (open <= 0.0)
        discard;

    // patches: broad drifts, clumps and grain, each only where a pixel is small enough to show it
    float2 p = world.xz * _SWSnowParams2.x;
    float wide = max(length(right.xz), length(down.xz)) * _SWSnowParams2.x;
    float broad = Grain(p, 0.35, 0.0, wide);
    float mid = Grain(p, 2.1, 17.0, wide);
    float fine = Grain(p, 17.0, 5.0, wide);
    float noise = broad * 0.45 + mid * 0.35 + fine * 0.2;

    // early spring: what is left lies in drifts some tens of metres wide, over about a third of the ground
    float amount = abs(_SWSnowParams.x);
    if (_SWSnowParams.x < 0.0)
        amount *= smoothstep(0.51, 0.63, ValueNoise(world.xz * 0.032 + 31.0) * 0.7 + ValueNoise(world.xz * 0.11 + 7.0) * 0.3);

    float cover = smoothstep(0.08, 0.6, slope * open * amount * 1.6 - (1.0 - noise) * 0.65) * dusting;
    if (cover <= 0.004)
        discard;

    // Snow evens the surface out, with a soft unevenness of its own. It keeps the slope: were a hillside lit as if it faced
    // straight up, the game's ambient occlusion would take the hill for something that shades it, and draw lines over it.
    float metres = eye * abs(texel.y / glstate_matrix_projection._m11);
    float3 even = Around(pixel, n, depth, clamp(0.12 / metres, 1.0, 40.0));
    float2 bump = float2(mid - Grain(p, 2.1, float2(17.6, 17.0), wide), mid - Grain(p, 2.1, float2(17.0, 17.6), wide));
    float3 snow = normalize(lerp(n, even, _SWSnowParams2.y) + float3(bump.x, 0, bump.y) * 0.25);

    float3 colour = _SWSnowColor.rgb * lerp(0.93, 1.03, fine);
    // thermal sights read brightness as heat: snow is cold
    if (_ThermalVisionOn > 0.0)
        colour = 0.05;

    Targets o;
    o.diffuse = float4(saturate(colour), cover);
    o.specular = float4(0.028, 0.028, 0.03, cover);
    o.normal = float4(snow * 0.5 + 0.5, cover);
    o.emission = float4(_SWSnowParams2.zzz, cover);
    // a hair closer than the ground: passes the depth test where the ground is still what the depth buffer holds, and
    // fails where water was drawn over it since
    o.depth = saturate(depth * (1.0 + _SWSnowParams2.w) + 1e-7);
    return o;
}
