using Unity.Mathematics;

namespace BDY
{
    public static class VoxelMaterial
    {
        public const byte Sand = 0;
        public const byte Rock = 1;
    }

    /// <summary>Test tepesinin şekli. Kum yamaçları durulma açısının altındadır.</summary>
    public struct HillShape
    {
        public float peak;
        public float slope;
        public float round;
        public float radius;
        public float noiseAmplitude;
        public float coreHeight;

        public const int RockCount = 5;

        public static HillShape Create(float peak)
        {
            var s = new HillShape { peak = peak, slope = 0.57f, round = 4f, noiseAmplitude = 0.15f, coreHeight = peak * 0.47f };
            s.radius = peak / s.slope + s.round;
            return s;
        }

        public float BaseHeight(float r) => math.max(0f, slope * (radius - math.sqrt(r * r + round * round)));

        public float Height(float x, float z)
        {
            float h = BaseHeight(math.sqrt(x * x + z * z));
            return math.max(0f, h + noiseAmplitude * noise.snoise(new float2(x, z) * 0.1f) * math.saturate(h));
        }

        /// <summary>Yüzeyden çıkan ve gömülü kayalar. Ölçüler 30 m'lik tepeye göredir.</summary>
        public void Rock(int i, out float3 c, out float3 r)
        {
            switch (i)
            {
                case 0: c = new float3(7f, 8.3f, 42f); r = new float3(3f, 2.2f, 2.5f); break;
                case 1: c = new float3(-13f, 9.8f, 38f); r = new float3(2.5f, 3f, 2.5f); break;
                case 2: c = new float3(-2f, 5f, 40f); r = new float3(2.5f, 1.8f, 2.5f); break;
                case 3: c = new float3(0f, 21f, -10f); r = new float3(5f, 3f, 4f); break;
                default: c = new float3(20f, 12f, 18f); r = new float3(4f, 3f, 5f); break;
            }
            float k = peak / 30f;
            c *= k;
            r *= k;
        }

        public float RockDistance(float3 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < RockCount; i++)
            {
                Rock(i, out var c, out var r);
                best = math.min(best, (math.length((p - c) / r) - 1f) * math.cmin(r));
            }
            return best;
        }

        /// <summary>Hücrenin doluluğu (0-255) ve malzemesi. p hücre merkezidir.</summary>
        public void Sample(float3 p, float voxel, out byte fill, out byte mat)
        {
            float column = math.saturate((Height(p.x, p.z) - (p.y - voxel * 0.5f)) / voxel);
            float rockDistance = RockDistance(p);
            float rockFill = math.saturate(0.5f - rockDistance / voxel);
            fill = (byte)math.round(math.max(column, rockFill) * 255f);
            mat = Material(p, voxel, rockDistance);
        }

        public byte Material(float3 p, float voxel, float rockDistance)
        {
            bool core = p.y < coreHeight - math.length(p.xz) * 0.45f;
            return core || rockDistance < voxel * 0.5f ? VoxelMaterial.Rock : VoxelMaterial.Sand;
        }
    }
}
