using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace BDY
{
    [BurstCompile]
    public unsafe struct GenerateJob : IJobParallelFor
    {
        public VoxelAccess voxels;
        public HillShape hill;
        [ReadOnly] public NativeArray<int> list;
        /// <summary>true: chunk tamamen dolu, yalnızca malzeme hesaplanır.</summary>
        public bool solid;
        [NativeDisableParallelForRestriction] public NativeArray<long> units;

        public void Execute(int n)
        {
            int ci = list[n];
            var h = voxels.chunks[ci];
            int3 first = voxels.ChunkCoord(ci) * VoxelAccess.Size;
            long sum = 0;
            for (int y = 0; y < VoxelAccess.Size; y++)
            for (int z = 0; z < VoxelAccess.Size; z++)
            for (int x = 0; x < VoxelAccess.Size; x++)
            {
                int i = VoxelAccess.Local(x, y, z);
                float3 p = voxels.Center(first + new int3(x, y, z));
                byte fill = 255, mat;
                if (solid) mat = hill.Material(p, voxels.voxel, hill.RockDistance(p));
                else hill.Sample(p, voxels.voxel, out fill, out mat);
                h.fill[i] = fill;
                h.mat[i] = mat;
                sum += fill;
            }
            units[n] = sum;
        }
    }

    public struct Brush
    {
        public float3 center;
        public float3 right, up, forward;
        public float3 axes;
        public float exponent;
        public float radius;       // arama yarıçapı (m)
        public float budget;       // kaldırılacak miktar (kum birimi)
        public float rockCost;     // kayada birim başına maliyet

        public const int Buckets = 64;

        /// <summary>Merkeze şekilli uzaklık, 0..Buckets. Dışarıdaysa -1.</summary>
        public int Bucket(float3 p)
        {
            float3 d = p - center;
            float3 q = math.abs(new float3(math.dot(d, right), math.dot(d, up), math.dot(d, forward))) / (axes * radius);
            float t = math.pow(math.pow(q.x, exponent) + math.pow(q.y, exponent) + math.pow(q.z, exponent), 1f / exponent);
            return t < 1f ? (int)(t * Buckets) : -1;
        }
    }

    [BurstCompile]
    public unsafe struct BrushHistogramJob : IJobParallelFor
    {
        public VoxelAccess voxels;
        public Brush brush;
        public int3 min, max;
        [ReadOnly] public NativeArray<int> list;
        [NativeDisableParallelForRestriction] public NativeArray<float> histogram;

        public void Execute(int n)
        {
            int ci = list[n];
            var h = voxels.chunks[ci];
            int3 first = voxels.ChunkCoord(ci) * VoxelAccess.Size;
            int3 a = math.max(min - first, 0), b = math.min(max - first, VoxelAccess.Size - 1);
            for (int y = a.y; y <= b.y; y++)
            for (int z = a.z; z <= b.z; z++)
            for (int x = a.x; x <= b.x; x++)
            {
                int i = VoxelAccess.Local(x, y, z);
                byte f = h.fill[i];
                if (f == 0) continue;
                int bucket = brush.Bucket(voxels.Center(first + new int3(x, y, z)));
                if (bucket < 0) continue;
                histogram[n * Brush.Buckets + bucket] += h.mat[i] == VoxelMaterial.Rock ? f * brush.rockCost : f;
            }
        }
    }

    [BurstCompile]
    public unsafe struct BrushApplyJob : IJobParallelFor
    {
        public VoxelAccess voxels;
        public Brush brush;
        public int3 min, max;
        public int cutBucket;
        public float cutFraction;
        [ReadOnly] public NativeArray<int> list;
        [WriteOnly] public NativeArray<long> removed;
        [WriteOnly] public NativeArray<long> removedRock;
        [WriteOnly] public NativeArray<int> masks;

        public void Execute(int n)
        {
            int ci = list[n];
            var h = voxels.chunks[ci];
            int3 first = voxels.ChunkCoord(ci) * VoxelAccess.Size;
            int3 a = math.max(min - first, 0), b = math.min(max - first, VoxelAccess.Size - 1);
            long sum = 0, rock = 0;
            int mask = 0;
            float carry = 0.5f;
            for (int y = a.y; y <= b.y; y++)
            for (int z = a.z; z <= b.z; z++)
            for (int x = a.x; x <= b.x; x++)
            {
                int i = VoxelAccess.Local(x, y, z);
                int f = h.fill[i];
                if (f == 0) continue;
                int bucket = brush.Bucket(voxels.Center(first + new int3(x, y, z)));
                if (bucket < 0 || bucket > cutBucket) continue;
                int take = f;
                if (bucket == cutBucket)
                {
                    carry += f * cutFraction;
                    take = math.min(f, (int)carry);
                    carry -= take;
                }
                if (take <= 0) continue;
                h.fill[i] = (byte)(f - take);
                sum += take;
                if (h.mat[i] == VoxelMaterial.Rock) rock += take;
                mask |= NeighbourMask.Of(new int3(x, y, z));
            }
            removed[n] = sum;
            removedRock[n] = rock;
            masks[n] = mask;
        }
    }

    /// <summary>Chunk sınırına yakın bir hücre değişince hangi komşuların etkilendiği (27 bit).</summary>
    public static class NeighbourMask
    {
        public static int Of(int3 local)
        {
            if (math.all(local >= 2) && math.all(local < VoxelAccess.Size - 2)) return 1 << 13;
            int3 lo = math.clamp((local - 2) >> 5, -1, 1);
            int3 hi = math.clamp((local + 2) >> 5, -1, 1);
            int mask = 0;
            for (int y = lo.y; y <= hi.y; y++)
            for (int z = lo.z; z <= hi.z; z++)
            for (int x = lo.x; x <= hi.x; x++)
                mask |= 1 << ((x + 1) + 3 * ((z + 1) + 3 * (y + 1)));
            return mask;
        }

        public static int3 Offset(int bit) => new int3(bit % 3, bit / 9, bit / 3 % 3) - 1;
    }

    /// <summary>
    /// Kayan kum. Hücreler doluluk taşır; malzeme yalnızca aktarılır, asla yaratılmaz ya da silinmez.
    /// Aynı renkteki chunk'lar birbirine komşu olmadığı için paralel çalışır.
    /// </summary>
    [BurstCompile]
    public unsafe struct SandJob : IJobParallelFor
    {
        public VoxelAccess voxels;
        public float repose;   // tan(durulma açısı)
        public uint tick;
        // Renk grupları aynı dizilerin ayrı aralıklarını kullanır.
        [ReadOnly, NativeDisableContainerSafetyRestriction] public NativeArray<int> list;
        [NativeDisableParallelForRestriction, NativeDisableContainerSafetyRestriction] public NativeArray<int> masks;
        [NativeDisableParallelForRestriction, NativeDisableContainerSafetyRestriction] public NativeArray<float4> flow; // xyz konum, w taşınan birim

        public void Execute(int n)
        {
            int ci = list[n];
            var h = voxels.chunks[ci];
            int3 first = voxels.ChunkCoord(ci) * VoxelAccess.Size;
            int mask = 0;
            float4 moved = 0;
            const int Layer = VoxelAccess.Size * VoxelAccess.Size;

            for (int y = 0; y < VoxelAccess.Size; y++)
            for (int zi = 0; zi < VoxelAccess.Size; zi++)
            for (int xi = 0; xi < VoxelAccess.Size; xi++)
            {
                int x = (tick & 1) != 0 ? VoxelAccess.Size - 1 - xi : xi;
                int z = (tick & 2) != 0 ? VoxelAccess.Size - 1 - zi : zi;
                int i = VoxelAccess.Local(x, y, z);
                int f = h.fill[i];
                if (f == 0 || h.mat[i] != VoxelMaterial.Sand) continue;
                // Gömülü hücre: hemen altı ve üstü dolu.
                if (f == 255 && y > 0 && y < VoxelAccess.Size - 1 && h.fill[i - Layer] == 255 && h.fill[i + Layer] == 255) continue;

                var l = new int3(x, y, z);
                int3 g = first + l;

                // 1) Altı boşsa düş.
                int room = Room(g - new int3(0, 1, 0), out byte* bf, out byte* bm);
                if (room > 0)
                {
                    int amount = math.min(f, room);
                    Move(h.fill + i, bf, bm, amount);
                    f -= amount;
                    mask |= NeighbourMask.Of(l) | NeighbourMask.Of(l - new int3(0, 1, 0));
                    moved = new float4(voxels.Center(g), moved.w + amount);
                    if (f == 0) continue;
                }

                // 2) Sütun tepesine yakınsa, komşu sütun yeterince alçaksa yana kay.
                // Üstteki yarım hücre de sütunun yüksekliğine sayılır; yoksa tepedeki kırıntı altını kilitler.
                int above = voxels.Read(g + new int3(0, 1, 0));
                if (above == 255) continue;
                uint start = math.hash(new int4(g, (int)tick));
                for (int k = 0; k < 8 && f > 0; k++)
                {
                    int dir = (int)((start + (uint)k) & 7);
                    int3 nb = g + Direction(dir);
                    int up = voxels.Read(nb + new int3(0, 1, 0));
                    int fn = voxels.Read(nb);
                    if (up == 255 || (up > 0 && fn < 255)) continue;

                    float other;
                    int3 target = nb;
                    if (fn == 255)
                    {
                        other = 1f + up / 255f;
                        target = nb + new int3(0, 1, 0);
                    }
                    else if (fn > 0) other = fn / 255f;
                    else
                    {
                        int f1 = voxels.Read(nb - new int3(0, 1, 0));
                        if (f1 > 0)
                        {
                            other = -1f + f1 / 255f;
                            if (f1 < 255) target = nb - new int3(0, 1, 0);
                        }
                        else
                        {
                            other = -2f + voxels.Read(nb - new int3(0, 2, 0)) / 255f;
                            target = nb - new int3(0, 1, 0);
                        }
                    }

                    float excess = (f + above) / 255f - other - repose * ((dir & 1) == 0 ? 1f : 1.41421f);
                    if (excess <= 0f) continue;
                    int amount = math.min(f, (int)(excess * 127.5f));
                    if (amount < 3 && amount < f) continue;
                    amount = math.min(amount, Room(target, out byte* tf, out byte* tm));
                    if (amount <= 0) continue;
                    Move(h.fill + i, tf, tm, amount);
                    f -= amount;
                    mask |= NeighbourMask.Of(l) | NeighbourMask.Of(target - first);
                    moved = new float4(voxels.Center(target), moved.w + amount);
                }
            }
            masks[n] = mask;
            flow[n] = moved;
        }

        static int3 Direction(int i)
        {
            switch (i)
            {
                case 0: return new int3(1, 0, 0);
                case 1: return new int3(1, 0, 1);
                case 2: return new int3(0, 0, 1);
                case 3: return new int3(-1, 0, 1);
                case 4: return new int3(-1, 0, 0);
                case 5: return new int3(-1, 0, -1);
                case 6: return new int3(0, 0, -1);
                default: return new int3(1, 0, -1);
            }
        }

        int Room(int3 g, out byte* fill, out byte* mat)
        {
            fill = null;
            mat = null;
            if (!voxels.Inside(g)) return 0;
            var h = voxels.chunks[voxels.ChunkIndex(g >> 5)];
            if (h.state != ChunkState.Stored) return 0;
            int i = VoxelAccess.Local(g.x & 31, g.y & 31, g.z & 31);
            fill = h.fill + i;
            mat = h.mat + i;
            if (*fill > 0 && *mat != VoxelMaterial.Sand) return 0;
            return 255 - *fill;
        }

        static void Move(byte* from, byte* to, byte* toMat, int amount)
        {
            *from = (byte)(*from - amount);
            *to = (byte)(*to + amount);
            *toMat = VoxelMaterial.Sand;
        }
    }
}
