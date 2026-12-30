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
        public float rockCost;     // kayada birim başına maliyet; 0: kayaya dokunmaz

        public const int Buckets = 64;

        /// <summary>Merkeze şekilli uzaklık, 0..Buckets. Dışarıdaysa -1.</summary>
        public int Bucket(float3 p)
        {
            float3 d = p - center;
            float3 q = math.abs(new float3(math.dot(d, right), math.dot(d, up), math.dot(d, forward))) / (axes * radius);
            if (math.cmax(q) >= 1f) return -1;
            // Yaygın iki şekil üs almadan hesaplanır; büyük vuruşta milyonlarca voxel gezilir.
            float t;
            if (exponent == 2f) t = math.length(q);
            else if (exponent == 4f)
            {
                float3 s = q * q;
                t = math.sqrt(math.sqrt(math.dot(s, s)));
            }
            else t = math.pow(math.pow(q.x, exponent) + math.pow(q.y, exponent) + math.pow(q.z, exponent), 1f / exponent);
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
                if (f == 0 || h.mat[i] == VoxelMaterial.Rock && brush.rockCost <= 0f) continue;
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
        [NativeDisableParallelForRestriction] public NativeArray<ulong> wakes;   // chunk başına 27

        public void Execute(int n)
        {
            int ci = list[n];
            var h = voxels.chunks[ci];
            int3 first = voxels.ChunkCoord(ci) * VoxelAccess.Size;
            int3 a = math.max(min - first, 0), b = math.min(max - first, VoxelAccess.Size - 1);
            long sum = 0, rock = 0;
            ulong* wake = (ulong*)wakes.GetUnsafePtr() + n * WakeMap.Slots;
            UnsafeUtility.MemClear(wake, WakeMap.Slots * sizeof(ulong));
            float carry = 0.5f;
            int3 marked = int.MinValue, markedHigh = int.MinValue;
            for (int y = a.y; y <= b.y; y++)
            for (int z = a.z; z <= b.z; z++)
            for (int x = a.x; x <= b.x; x++)
            {
                int i = VoxelAccess.Local(x, y, z);
                int f = h.fill[i];
                if (f == 0 || h.mat[i] == VoxelMaterial.Rock && brush.rockCost <= 0f) continue;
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
                // Uyanacak bloklar aynıysa yeniden işaretleme.
                var local = new int3(x, y, z);
                int3 low = (local - 2) >> 3, high = (local + 2) >> 3;
                if (math.all(low == marked) && math.all(high == markedHigh)) continue;
                marked = low;
                markedHigh = high;
                WakeMap.Mark(wake, local);
            }
            removed[n] = sum;
            removedRock[n] = rock;
        }
    }

    /// <summary>
    /// Uyku haritası: her chunk 4×4×4 adet 8'lik bloktur (64 bit). Bir iş, kendi chunk'ı ve
    /// 26 komşusu için hangi blokların uyanacağını yazar.
    /// </summary>
    public static unsafe class WakeMap
    {
        public const int Slots = 27;

        public static int3 Offset(int slot) => new int3(slot % 3, slot / 9, slot / 3 % 3) - 1;

        /// <summary>local'deki değişiklik 2 hücre içindeki blokları uyandırır.</summary>
        public static void Mark(ulong* slots, int3 local)
        {
            int3 lo = (local - 2) >> 3, hi = (local + 2) >> 3;
            for (int y = lo.y; y <= hi.y; y++)
            for (int z = lo.z; z <= hi.z; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                var block = new int3(x, y, z);
                int3 chunk = block >> 2, inner = block & 3;
                slots[(chunk.x + 1) + 3 * ((chunk.z + 1) + 3 * (chunk.y + 1))] |= 1UL << (inner.x + 4 * (inner.z + 4 * inner.y));
            }
        }
    }

}
