Shader "Arena/EnergyShield"
{
    Properties
    {
        _Color ("Team color (set per shield)", Color) = (0.35, 0.85, 1, 1)
        _FillOpacity ("Plate opacity", Range(0, 1)) = 0.16
        _EdgeOpacity ("Edge opacity", Range(0, 1)) = 0.5
        _EdgeWidth ("Edge width (share of the plate)", Range(0.02, 0.6)) = 0.14
        _GrazeBoost ("Boost at grazing angles", Range(0, 4)) = 1.2
        _BackgroundCut ("Background darkening", Range(0, 1)) = 0.45
        _BreathSpeed ("Breathing speed", Range(0, 6)) = 1.6
        _HitSpeed ("Hit ring speed", Range(0.2, 6)) = 2.4
        _HitRecoil ("Plate recoil on a hit", Range(0, 0.3)) = 0.07
        _BreakSpread ("Break spread", Range(0, 2)) = 0.55
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend One OneMinusSrcAlpha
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

            #define MAX_HITS 4

            fixed4 _Color;
            half _FillOpacity, _EdgeOpacity, _EdgeWidth, _GrazeBoost, _BackgroundCut;
            half _BreathSpeed, _HitSpeed, _HitRecoil, _BreakSpread;
            float4 _Shape;
            float4 _State;
            float _Clock;
            float4 _Hits[MAX_HITS];

            struct appdata
            {
                float4 vertex : POSITION;
                float4 plate : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 look : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 view : TEXCOORD2;
            };

            v2f vert (appdata v)
            {
                float radius = max(0.01, _Shape.x);
                float seed = v.plate.z;
                float angle = v.plate.x / radius;
                float3 outward = float3(sin(angle), 0.0, cos(angle));
                float3 center = outward * radius + float3(0.0, v.plate.y, 0.0);
                float level = v.plate.y / max(0.01, _Shape.y);

                float wave = 0.0;
                float impact = 0.0;
                for (int k = 0; k < MAX_HITS; k++)
                {
                    float age = _Clock - _Hits[k].z;
                    float reach = length(v.plate.xy - _Hits[k].xy);
                    float ring = reach - age * _HitSpeed;
                    wave += _Hits[k].w * exp(-age * 2.6 - ring * ring * 22.0);
                    impact += _Hits[k].w * exp(-age * 5.0 - reach * reach * 11.0);
                }

                float raise = saturate((_State.x - level * 0.6 - seed * 0.15) * 4.0);
                float landing = raise * (1.0 - raise) * 4.0;
                float burst = saturate((_State.y - seed * 0.65) / 0.35);
                float breath = 0.5 + 0.5 * sin(_Clock * _BreathSpeed + v.plate.x * 2.2);

                float fill = _FillOpacity * (0.75 + 0.5 * breath) + 0.5 * wave + 0.8 * impact + 0.25 * _State.w;
                float edge = _EdgeOpacity + 0.6 * wave + impact + 0.5 * _State.w;
                bool isWorn = seed > _State.z * 0.85 + 0.15;
                float flicker = isWorn ? (sin(_Clock * 31.0 + seed * 90.0) > 0.2 ? 0.3 : 0.03) : 1.0;
                fill = (fill + 0.5 * (landing + burst)) * flicker;
                edge = (edge + landing + burst) * flicker;

                float fade = raise * (1.0 - burst);
                float size = raise * (1.0 - 0.45 * burst);
                float3 position = center + (v.vertex.xyz - center) * size;
                position += outward * (0.12 * (1.0 - raise) + _BreakSpread * burst - _HitRecoil * saturate(impact + 0.6 * wave));
                position.y -= 0.3 * burst * burst;

                v2f o;
                o.pos = UnityObjectToClipPos(float4(position, 1.0));
                o.look = float4(fill * fade, edge * fade, v.plate.w, saturate(impact + 0.4 * wave + 0.35 * landing + 0.5 * _State.w));
                o.normal = UnityObjectToWorldNormal(outward);
                o.view = WorldSpaceViewDir(float4(position, 1.0));
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float rim = i.look.z;
                float aa = fwidth(rim);
                float border = smoothstep(1.0 - _EdgeWidth - aa, 1.0 - _EdgeWidth + aa, rim);
                float graze = 1.0 - abs(dot(normalize(i.normal), normalize(i.view)));
                float opacity = saturate(i.look.x * lerp(0.65, 1.35, rim * rim) * (1.0 + _GrazeBoost * graze * graze) + border * i.look.y);
                float3 color = lerp(_Color.rgb, 1.0, i.look.w);
                return fixed4(color * opacity, opacity * _BackgroundCut);
            }
            ENDCG
        }
    }
}
