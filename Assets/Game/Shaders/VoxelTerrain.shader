Shader "BDY/VoxelTerrain"
{
    Properties
    {
        _SandColor ("Kum", Color) = (0.78, 0.62, 0.38, 1)
        _RockColor ("Kaya", Color) = (0.38, 0.36, 0.35, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            // Kum içinden bakınca gökyüzü görünmesin: arka yüzler de çizilir.
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_SandDetail); SAMPLER(sampler_SandDetail);   // SandDetail.cs üretir

            CBUFFER_START(UnityPerMaterial)
                half4 _SandColor;
                half4 _RockColor;
                float _Local;   // 1: desen objeyle birlikte döner (kopmuş kaya)
            CBUFFER_END

            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 position : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; float3 at : TEXCOORD2; float3 facing : TEXCOORD3; half4 color : COLOR; };

            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float ValueNoise(float3 p)
            {
                float3 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.world = TransformObjectToWorld(v.position.xyz);
                o.position = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.at = _Local > 0.5 ? v.position.xyz : o.world;
                o.facing = _Local > 0.5 ? v.normal : o.normal;
                o.color = v.color;
                return o;
            }

            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                // Arka yüz = yerin içi. Etekler (color.g) iki yandan da yüzey gibi aydınlanır.
                if (!front && i.color.g < 0.5) return half4(_SandColor.rgb * 0.22, 1);
                float3 n = normalize(i.normal);
                half rock = smoothstep(0.3, 0.7, i.color.r);

                // Tane dokusu üç eksenden yansıtılır ki dik duvarlarda uzamasın.
                float3 face = normalize(i.facing);
                float3 w = pow(abs(face), 4.0);
                w /= w.x + w.y + w.z;
                float3 p = i.at * 0.7;   // döşeme yaklaşık 1,4 m
                half3 sx = SAMPLE_TEXTURE2D(_SandDetail, sampler_SandDetail, p.zy).rgb;
                half3 sy = SAMPLE_TEXTURE2D(_SandDetail, sampler_SandDetail, p.xz).rgb;
                half3 sz = SAMPLE_TEXTURE2D(_SandDetail, sampler_SandDetail, p.xy).rgb;
                half grain = sx.r * w.x + sy.r * w.y + sz.r * w.z - 0.5;
                float3 slope = float3(0.0, sx.g - 0.5, sx.b - 0.5).zyx * w.x
                             + float3(sy.g - 0.5, 0.0, sy.b - 0.5) * w.y
                             + float3(sz.g - 0.5, sz.b - 0.5, 0.0) * w.z;

                // Rüzgâr dalgacıkları: yalnız yatık kumda, uzakta söner.
                float warp = ValueNoise(i.world * 0.9) * 5.0 + ValueNoise(i.world * 0.23) * 9.0;
                float phase = dot(i.world.xz, float2(0.83, 0.56)) * 24.0 + warp;
                float calm = saturate((n.y - 0.75) * 6.0) * (1.0 - rock) * saturate(1.6 - fwidth(phase));
                float ripple = sin(phase);
                slope += float3(0.83, 0.0, 0.56) * (cos(phase) * 0.22 * calm);

                if (_Local > 0.5) slope = TransformObjectToWorldDir(slope, false);
                float3 bumped = normalize(n - slope * lerp(0.9, 1.8, rock));

                // Geniş, yumuşak ton farkları ve kayada katman çizgileri.
                float patches = ValueNoise(i.at * 0.3) - 0.5;
                float layers = ValueNoise(float3(0.0, i.at.y * 2.3, 0.0)) - 0.5;
                half3 sand = _SandColor.rgb * (1.0 + patches * 0.2 + layers * 0.08 + ripple * 0.035 * calm);
                half3 stone = _RockColor.rgb * (1.0 + patches * 0.3 + layers * 0.35);
                half3 albedo = lerp(sand, stone, rock) * (1.0 + grain * lerp(0.55, 0.8, rock));

                Light light = GetMainLight(TransformWorldToShadowCoord(i.world));
                // Kum ışığı yumuşak dağıtır; gölgeye dönen yüz birden kararmaz.
                half direct = saturate((dot(bumped, light.direction) + 0.25) / 1.25);
                half3 lit = albedo * (light.color * (direct * light.shadowAttenuation) + SampleSH(bumped));
                return half4(lit, 1);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
