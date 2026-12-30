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

    /// <summary>
    /// Kayan kum. Hücreler doluluk taşır; malzeme yalnızca aktarılır, asla yaratılmaz ya da silinmez.
    /// Aynı renkteki chunk'lar birbirine komşu olmadığı için paralel çalışır.
    /// </summary>
    [BurstCompile]
    public unsafe struct SandJob : IJobParallelFor
    {
        public VoxelAccess voxels;
        public float repose;   // tan(durulma açısı)
        public int rollReach;   // bir adımda en fazla kaç hücre yuvarlanır (0-12)
        public uint tick;
        // Renk grupları aynı dizilerin ayrı aralıklarını kullanır.
        [ReadOnly, NativeDisableContainerSafetyRestriction] public NativeArray<int> list;
        [ReadOnly, NativeDisableContainerSafetyRestriction] public NativeArray<ulong> blocks;   // uyanık 8³ bloklar
        [NativeDisableParallelForRestriction, NativeDisableContainerSafetyRestriction] public NativeArray<ulong> wakes;
        [NativeDisableParallelForRestriction, NativeDisableContainerSafetyRestriction] public NativeArray<float4> flow; // xyz konum, w taşınan birim

        public void Execute(int n)
        {
            int ci = list[n];
            var h = voxels.chunks[ci];
            int3 first = voxels.ChunkCoord(ci) * VoxelAccess.Size;
            ulong* wake = (ulong*)wakes.GetUnsafePtr() + n * WakeMap.Slots;
            UnsafeUtility.MemClear(wake, WakeMap.Slots * sizeof(ulong));
            float4 moved = 0;
            const int Layer = VoxelAccess.Size * VoxelAccess.Size;

            ulong awake = blocks[n];
            for (int y = 0; y < VoxelAccess.Size; y++)
            for (int zi = 0; zi < VoxelAccess.Size; zi++)
            for (int xi = 0; xi < VoxelAccess.Size; xi++)
            {
                int x = (tick & 1) != 0 ? VoxelAccess.Size - 1 - xi : xi;
                int z = (tick & 2) != 0 ? VoxelAccess.Size - 1 - zi : zi;
                if ((awake & (1UL << ((x >> 3) + 4 * ((z >> 3) + 4 * (y >> 3))))) == 0)
                {
                    xi |= 7;   // uyuyan bloğun kalanını atla
                    continue;
                }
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
                    int3 rest = Roll(g - new int3(0, 1, 0), math.min(f, room), math.hash(new int4(g, (int)tick)));
                    int amount = math.min(math.min(f, room), Room(rest, out bf, out bm));
                    Move(h.fill + i, bf, bm, amount);
                    f -= amount;
                    WakeMap.Mark(wake, l);
                    WakeMap.Mark(wake, rest - first);
                    moved = new float4(voxels.Center(rest), moved.w + amount);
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
                    float excess = Excess(g, dir, (f + above) / 255f, out int3 target);
                    if (excess <= 0f) continue;
                    int amount = math.min(f, (int)(excess * 127.5f));
                    // Gözle görülmeyen kırıntı aktarımları kaymayı dakikalarca uzatır; yapılmaz.
                    if (amount < 32 && amount < f) continue;
                    target = Roll(target, amount, start + (uint)k);
                    amount = math.min(amount, Room(target, out byte* tf, out byte* tm));
                    if (amount <= 0) continue;
                    Move(h.fill + i, tf, tm, amount);
                    f -= amount;
                    WakeMap.Mark(wake, l);
                    WakeMap.Mark(wake, target - first);
                    moved = new float4(voxels.Center(target), moved.w + amount);
                }
            }
            flow[n] = moved;
        }

        /// <summary>g'deki height (hücre) yüksekliğindeki kum dir yönüne akar mı? Akıyorsa pozitif döner.</summary>
        float Excess(int3 g, int dir, float height, out int3 target)
        {
            int3 nb = g + Direction(dir);
            target = nb;
            int up = voxels.Read(nb + new int3(0, 1, 0));
            int fn = voxels.Read(nb);
            if (up == 255 || (up > 0 && fn < 255)) return -1f;

            float other;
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
            return height - other - repose * ((dir & 1) == 0 ? 1f : 1.41421f);
        }

        /// <summary>
        /// Kayan kumu yamaç boyunca duracağı yere doğru tek adımda taşır. Aynı anda
        /// çalışan aynı renkteki chunk'ların birbirinin hücrelerine yazmaması için rollReach 12'yi geçmemelidir.
        /// </summary>
        int3 Roll(int3 g, int amount, uint seed)
        {
            for (int step = 0; step < rollReach; step++)
            {
                if (Room(g - new int3(0, 1, 0), out _, out _) > 0)
                {
                    g.y--;
                    continue;
                }
                float height = math.min(voxels.Read(g) + amount, 255) / 255f;
                bool moved = false;
                for (int k = 0; k < 8 && !moved; k++)
                {
                    int dir = (int)((seed + (uint)(step + k)) & 7);
                    if (Excess(g, dir, height, out int3 next) > 0f && Room(next, out _, out _) > 0)
                    {
                        g = next;
                        moved = true;
                    }
                }
                if (!moved) break;
            }
            return g;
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
