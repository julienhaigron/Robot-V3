Shader "Arena/ObjectiveOverlay"
{
    Properties
    {
        _NeutralColor ("Neutral", Color) = (0.855, 0.894, 0.925, 1)
        _AllyColor ("Held by the player", Color) = (0.239, 0.545, 1, 1)
        _EnemyColor ("Held by the enemy", Color) = (1, 0.302, 0.302, 1)
        _FillOpacity ("Fill opacity", Range(0, 0.5)) = 0.05
        _FillPulseOpacity ("Fill opacity on the wave", Range(0, 0.5)) = 0.07
        _FlashOpacity ("Score flash opacity", Range(0, 1)) = 0.4
        _SeamWidth ("Seam width", Range(0.005, 0.2)) = 0.045
        _SeamGlowWidth ("Seam glow width", Range(0.01, 0.4)) = 0.14
        _SeamOpacity ("Seam opacity", Range(0, 1)) = 0.95
        _SeamGlowOpacity ("Seam glow opacity", Range(0, 1)) = 0.28
        _ContourWidth ("Contour width", Range(0.01, 0.3)) = 0.07
        _ContourOpacity ("Contour opacity", Range(0, 1)) = 0.95
        _DashLength ("Contested dash length", Range(0.05, 1)) = 0.34
        _DashSpeed ("Contested dash speed", Range(0, 3)) = 0.7
        _WaveScale ("Wave scale", Range(0.2, 4)) = 1.4
        _WaveSpeed ("Wave speed", Range(0, 6)) = 2.2
        _DimOpacity ("Out of sight opacity", Range(0, 1)) = 0.45
    }
    SubShader
    {
        Tags { "Queue" = "Transparent-12" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest LEqual
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "HexGrid.cginc"

            #define MAX_AREAS 8

            sampler2D _ObjectiveData;
            float4 _ObjectiveGrid;
            float4 _AreaCenters[MAX_AREAS];
            float4 _AreaStates[MAX_AREAS];
            fixed4 _NeutralColor, _AllyColor, _EnemyColor;
            half _FillOpacity, _FillPulseOpacity, _FlashOpacity;
            half _SeamWidth, _SeamGlowWidth, _SeamOpacity, _SeamGlowOpacity;
            half _ContourWidth, _ContourOpacity, _DashLength, _DashSpeed;
            half _WaveScale, _WaveSpeed, _DimOpacity;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float2 grid : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.grid = v.vertex.xz;
                return o;
            }

            int AreaAt (float2 _axial)
            {
                float2 cell = HexCellOf(_axial);
                if (cell.x < 0.0 || cell.y < 0.0 || cell.x >= _ObjectiveGrid.x || cell.y >= _ObjectiveGrid.y)
                    return 0;
                return (int)round(tex2Dlod(_ObjectiveData, float4((cell + 0.5) / _ObjectiveGrid.xy, 0.0, 0.0)).r * 255.0);
            }

            float3 StateColor (float _state, float _wavePhase)
            {
                if (_state > 2.5)
                    return fmod(floor(_wavePhase / 3.14159265), 2.0) != 0.0 ? _EnemyColor.rgb : _AllyColor.rgb;
                return _state > 1.5 ? _EnemyColor.rgb : _state > 0.5 ? _AllyColor.rgb : _NeutralColor.rgb;
            }

            float4 Over (float4 _below, float3 _color, float _alpha)
            {
                float alpha = _alpha + _below.a * (1.0 - _alpha);
                float3 color = alpha > 0.0001 ? (_color * _alpha + _below.rgb * _below.a * (1.0 - _alpha)) / alpha : _color;
                return float4(color, alpha);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float inner = _ObjectiveGrid.z;
                float outer = _ObjectiveGrid.w;
                float pixel = max(fwidth(i.grid.x), fwidth(i.grid.y));
                float2 local;
                float2 axial = HexAxialOf(i.grid, inner, outer, local);
                int area = AreaAt(axial);

                float contourDistance = 1e4;
                float contourAlong = 0.0;
                int contourArea = 0;
                float seamDistance = 1e4;
                [unroll]
                for (int k = 0; k < 6; k++)
                {
                    int neighbor = AreaAt(axial + s_hexNeighbors[k]);
                    float edge = inner - dot(local, s_hexNormals[k]);
                    if (neighbor != area)
                    {
                        if (edge < contourDistance)
                        {
                            contourDistance = edge;
                            contourAlong = dot(i.grid, s_hexTangents[k]);
                            contourArea = area > 0 ? area : neighbor;
                        }
                    }
                    else if (area > 0)
                        seamDistance = min(seamDistance, edge);
                }

                float halfContour = _ContourWidth * outer * 0.5;
                bool isOnContour = contourArea > 0 && contourDistance <= halfContour + pixel;
                if (area == 0 && !isOnContour)
                    discard;

                int index = (area > 0 ? area : contourArea) - 1;
                float4 center = _AreaCenters[index];
                float4 state = _AreaStates[index];
                if (state.x < -0.5)
                    discard;
                float2 tileCenter = i.grid - local;
                float phase = length(tileCenter - center.xy) / (2.0 * inner) * _WaveScale - _Time.y * _WaveSpeed;
                float pulse = max(0.0, cos(phase));
                float dim = state.y > 0.5 ? _DimOpacity : 1.0;
                float3 color = StateColor(state.x, phase);
                float4 result = float4(0.0, 0.0, 0.0, 0.0);

                if (area > 0)
                {
                    float3 flashColor = state.w > 1.5 ? _EnemyColor.rgb : _AllyColor.rgb;
                    result = Over(result, color, _FillOpacity + _FillPulseOpacity * pulse);
                    result = Over(result, flashColor, _FlashOpacity * state.z);

                    float seamStrength = 0.3 + 0.7 * pulse;
                    float glow = 1.0 - saturate(seamDistance / (_SeamGlowWidth * outer));
                    result = Over(result, color, glow * glow * seamStrength * _SeamGlowOpacity);
                    float core = 1.0 - smoothstep(_SeamWidth * outer * 0.5 - pixel, _SeamWidth * outer * 0.5 + pixel, seamDistance);
                    result = Over(result, color, core * seamStrength * _SeamOpacity);
                }

                if (contourArea > 0)
                {
                    float contourMask = 1.0 - smoothstep(halfContour - pixel, halfContour + pixel, contourDistance);
                    float3 contourColor = StateColor(state.x < 2.5 ? state.x : 1.0, 0.0);
                    if (state.x > 2.5)
                    {
                        float dash = frac(contourAlong / (2.0 * _DashLength * outer) - _Time.y * _DashSpeed);
                        contourColor = dash < 0.5 ? _AllyColor.rgb : _EnemyColor.rgb;
                    }
                    result = Over(result, contourColor, contourMask * _ContourOpacity);
                }

                result.a *= dim;
                result.rgb = lerp(result.rgb, dot(result.rgb, float3(0.3, 0.59, 0.11)).xxx, 1.0 - dim);
                return result;
            }
            ENDCG
        }
    }
}
