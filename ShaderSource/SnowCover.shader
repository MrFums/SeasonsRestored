// The Unity editor's way in (see Editor/BuildSnowCover.cs); build_bundle.py doesn't read this file, so keep the two in
// step. Built-in pipeline, deferred, D3D11.
Shader "Hidden/SeasonsRestored/SnowCover"
{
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
    }
}
