// The Unity editor's way in (see Editor/BuildSnowCover.cs); build_bundle.py doesn't read this file, so keep the two in
// step. Built-in pipeline, deferred, D3D11.
Shader "Hidden/SeasonsRestored/SnowCover"
{
    Properties
    {
        _SWSnowColor ("Snow", Color) = (0.70, 0.72, 0.75, 1)
        _SWSnowParams ("Amount, slope from, slope full, roof tolerance", Vector) = (0.6, 0.45, 0.8, 0.5)
        _SWSnowParams2 ("Patch scale, evening, emission, depth tolerance", Vector) = (1, 0.85, 0, 0.0002)
    }
    SubShader
    {
        Cull Off
        ZWrite Off

        Pass
        {
            Name "CopyNormals"
            ZTest Always
            HLSLPROGRAM
            #pragma target 5.0
            #pragma only_renderers d3d11
            #pragma vertex Vert
            #pragma fragment FragNormals
            #include "UnityCG.cginc"
            #include "SnowCover.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "Cover"
            ZTest LEqual
            // static things only: the game marks characters 1 and hands (with the weapon) 2
            Stencil
            {
                Ref 0
                ReadMask 3
                WriteMask 0
                Comp Equal
            }
            Blend 0 SrcAlpha OneMinusSrcAlpha, Zero One
            Blend 1 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            Blend 2 SrcAlpha OneMinusSrcAlpha, Zero One
            Blend 3 SrcAlpha OneMinusSrcAlpha, Zero One
            HLSLPROGRAM
            #pragma target 5.0
            #pragma only_renderers d3d11
            #pragma vertex Vert
            #pragma fragment FragCover
            #include "UnityCG.cginc"
            #include "SnowCover.hlsl"
            ENDHLSL
        }
    }
}
