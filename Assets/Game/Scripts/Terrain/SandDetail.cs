using UnityEngine;

namespace BDY
{
    /// <summary>
    /// Arazi shader'ının döşenen tane dokusu (r: ton, gb: kabartı eğimi). Kodda üretilir;
    /// mipmap'i olduğu için uzakta karıncalanmaz.
    /// </summary>
    public static class SandDetail
    {
        const int Size = 512;
        static Texture2D texture;

        public static void Apply()
        {
            if (texture == null) texture = Create();
            Shader.SetGlobalTexture("_SandDetail", texture);
        }

        static Texture2D Create()
        {
            var height = new float[Size * Size];
            var tone = new float[Size * Size];
            var random = new System.Random(1234);
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                // Yumuşak topaklar, üstünde tek tek taneler.
                float lumps = Noise(x, y, 16) * 0.5f + Noise(x, y, 40) * 0.3f + Noise(x, y, 128) * 0.2f;
                float grain = Noise(x, y, 256);
                float speck = (float)random.NextDouble();
                int i = y * Size + x;
                height[i] = lumps * 2.2f + grain * 0.9f + speck * 0.25f;
                float t = 0.5f + (grain - 0.5f) * 0.55f + (lumps - 0.5f) * 0.25f;
                // Seyrek koyu ve açık taneler.
                if (speck > 0.975f) t += 0.35f;
                else if (speck < 0.025f) t -= 0.3f;
                tone[i] = Mathf.Clamp01(t);
            }

            var pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int i = y * Size + x;
                float dx = height[y * Size + (x + 1) % Size] - height[y * Size + (x + Size - 1) % Size];
                float dy = height[(y + 1) % Size * Size + x] - height[(y + Size - 1) % Size * Size + x];
                pixels[i] = new Color(tone[i], 0.5f + dx * 0.8f, 0.5f + dy * 0.8f, 1f);
            }

            var result = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true)
            {
                name = "Kum dokusu",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 8,
            };
            result.SetPixels32(pixels);
            result.Apply(true, true);
            return result;
        }

        /// <summary>Doku kenarında dikiş vermeyen değer gürültüsü (0-1); cells: kenardaki hücre sayısı.</summary>
        static float Noise(int x, int y, int cells)
        {
            float fx = x * cells / (float)Size, fy = y * cells / (float)Size;
            int ix = (int)fx, iy = (int)fy;
            float tx = fx - ix, ty = fy - iy;
            tx = tx * tx * (3f - 2f * tx);
            ty = ty * ty * (3f - 2f * ty);
            return Mathf.Lerp(Mathf.Lerp(Value(ix, iy, cells), Value(ix + 1, iy, cells), tx),
                              Mathf.Lerp(Value(ix, iy + 1, cells), Value(ix + 1, iy + 1, cells), tx), ty);
        }

        static float Value(int x, int y, int cells)
        {
            unchecked
            {
                uint h = (uint)(x % cells) * 374761393u + (uint)(y % cells) * 668265263u + (uint)cells * 2246822519u;
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }
    }
}
