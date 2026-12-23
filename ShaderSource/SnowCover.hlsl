// SeasonsRestored: what the game's own snow shader (Hidden/Snowy) reads before it draws, made the way SPT 4.1 made it
// (EFT/SnowCopyNormalAndAlphaMask, which SPT 5.0's game no longer has): the G-buffer's normals, and in alpha whether snow
// may lie there. A material says no with an alpha of 0 in its colour: trees, bushes and grass, which have winter pictures.
//
// The same file is compiled by build_bundle.py (SW_BUNDLE) and by the Unity editor through SnowCover.shader.

#ifdef SW_BUNDLE
Texture2D _CameraGBufferTexture0 : register(t0);
Texture2D _CameraGBufferTexture2 : register(t1);
#else
Texture2D _CameraGBufferTexture0, _CameraGBufferTexture2;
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
    int3 pixel = int3(i.position.xy, 0);
    return float4(_CameraGBufferTexture2.Load(pixel).xyz, _CameraGBufferTexture0.Load(pixel).a > 0.0 ? 1.0 : 0.0);
}
