Shader "Arena/Floor"
{
    Properties
    {
        _Color ("Color", Color) = (0.36, 0.39, 0.43, 1)
        _TintVariation ("Tint variation per plate", Range(0, 0.3)) = 0.07
        _Glossiness ("Smoothness", Range(0, 1)) = 0.42
        _Metallic ("Metallic", Range(0, 1)) = 0.35
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        #include "HexGrid.cginc"

        fixed4 _Color;
        half _TintVariation;
        half _Glossiness;
        half _Metallic;
        float4x4 _ArenaGridWorldToLocal;
        float4 _ArenaHexRadii;

        struct Input
        {
            float3 worldPos;
            float3 worldNormal;
        };

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float2 local;
            float2 grid = mul(_ArenaGridWorldToLocal, float4(IN.worldPos - IN.worldNormal * 0.05, 1.0)).xz;
            float2 radii = _ArenaHexRadii.x > 0.0 ? _ArenaHexRadii.xy : float2(0.8660254, 1.0);
            float variation = (HexHash(HexCellOf(HexAxialOf(grid, radii.x, radii.y, local))) - 0.5) * 2.0 * _TintVariation;
            o.Albedo = _Color.rgb * (1.0 + variation);
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Alpha = 1.0;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
