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

            CBUFFER_START(UnityPerMaterial)
                half4 _SandColor;
                half4 _RockColor;
            CBUFFER_END

            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 position : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; half4 color : COLOR; };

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
                o.color = v.color;
                return o;
            }

            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                // Arka yüz = yerin içi. Etekler (color.g) iki yandan da yüzey gibi aydınlanır.
                if (!front && i.color.g < 0.5) return half4(_SandColor.rgb * 0.22, 1);
                float3 n = normalize(i.normal);
                // Katman çizgileri ve tanecik, kazılan derinliği okunur kılar.
                float grain = ValueNoise(i.world * 22.0) * 0.16 + ValueNoise(i.world * 3.1) * 0.14 + ValueNoise(i.world * 0.35) * 0.12;
                float layers = ValueNoise(float3(0.0, i.world.y * 2.3, 0.0)) * 0.07;
                half rock = smoothstep(0.3, 0.7, i.color.r);
                half3 albedo = lerp(_SandColor.rgb, _RockColor.rgb, rock) * (0.75 + grain + layers);

                Light light = GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 lit = albedo * (light.color * (saturate(dot(n, light.direction)) * light.shadowAttenuation) + SampleSH(n));
                return half4(lit, 1);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
