using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace BDY
{
    // Kayan kum, dağ şeklinde görünmez bir kabın içindeki sürtünmeli akışkandır: her voxel sütununun
    // yüzey yüksekliği 8 komşusuna akar, yamaç durulma açısının altına inince durur ve hiçbir sütun
    // ilk dağ yüzeyinin (kabın) üstüne kumla dolmaz. Yükseklikler 1/255 voxel birimindedir ve
    // tamsayı aktarılır; kum ne yaratılır ne silinir. Sütun dizileri dünya genelinde düzdür,
    // işler 32×32 sütunluk karolar (chunk'ın x,z'si) üzerinde paralel çalışır.

    public struct SandGrid
    {
        public const int Tile = VoxelAccess.Size;
        public const int Columns = Tile * Tile;
        public int2 tiles;

        public int2 Size => tiles * Tile;
        public int2 TileCoord(int t) => new int2(t % tiles.x, t / tiles.x);
        public int Index(int2 column) => column.x + Size.x * column.y;
        public int2 First(int t) => TileCoord(t) * Tile;

        public static int2 Offset(int k)
        {
            switch (k)
            {
                case 0: return new int2(1, 0);
                case 1: return new int2(1, 1);
                case 2: return new int2(0, 1);
                case 3: return new int2(-1, 1);
                case 4: return new int2(-1, 0);
                case 5: return new int2(-1, -1);
                case 6: return new int2(0, -1);
                default: return new int2(1, -1);
            }
        }
    }

    /// <summary>
    /// Voxellerden sütun durumunu çıkarır. Altı boş kalan kum önce aşağı oturur: kumdan tavan olmaz.
    /// </summary>
    [BurstCompile]
    public unsafe struct SandReadJob : IJobParallelFor
    {
        public VoxelAccess voxels;
        public HillShape hill;
        public SandGrid grid;
        [ReadOnly] public NativeArray<int> list;
        [NativeDisableParallelForRestriction] public NativeArray<int> surface, run, container;
        /// <summary>Karo başına oturan kumun dokunduğu (en alt, en üst) voxel; yoksa (max, -1).</summary>
        public NativeArray<int2> settled;

        public void Execute(int n)
        {
            int t = list[n];
            int2 first = grid.First(t);
            var touched = new int2(int.MaxValue, -1);
            for (int z = 0; z < SandGrid.Tile; z++)
            for (int x = 0; x < SandGrid.Tile; x++)
            {
                var column = first + new int2(x, z);
                int i = grid.Index(column);
                Column(column, ref touched, out int top, out int sand);
                surface[i] = top;
                run[i] = sand;
                float3 centre = voxels.Center(new int3(column.x, 0, column.y));
                container[i] = (int)math.round(hill.Height(centre.x, centre.z) / voxels.voxel * 255f);
            }
            settled[n] = touched;
        }

        void Column(int2 column, ref int2 touched, out int top, out int sand)
        {
            top = 0;
            sand = 0;
            int height = voxels.VoxelDims.y;
            int bottom = 0;      // süren kum parçasının ilk voxeli
            int units = 0;       // parçadaki kum
            int last = -1;       // parçada kum olan en üst voxel
            bool loose = false;  // parçada kumun altında boşluk var
            for (int y = 0; y <= height; y++)
            {
                byte fill = 0, mat = VoxelMaterial.Sand;
                bool barrier = y == height, stored = false;
                if (!barrier)
                {
                    var h = voxels.chunks[voxels.ChunkIndex(new int3(column.x, y, column.y) >> 5)];
                    stored = h.state == ChunkState.Stored;
                    if (stored)
                    {
                        int at = VoxelAccess.Local(column.x & 31, y & 31, column.y & 31);
                        fill = h.fill[at];
                        mat = h.mat[at];
                        barrier = fill > 0 && mat != VoxelMaterial.Sand;
                    }
                    else barrier = h.state == ChunkState.Solid;
                }

                if (!barrier)
                {
                    if (fill > 0)
                    {
                        if (units < (y - bottom) * 255) loose = true;
                        units += fill;
                        last = y;
                    }
                    continue;
                }

                if (units > 0)
                {
                    if (loose) Settle(column, bottom, last, units, ref touched);
                    top = bottom * 255 + units;
                    sand = units;
                }
                if (y < height)
                {
                    // Engel (kaya ya da dolu chunk): üstüne gelen kum ondan sonraki voxelden başlar.
                    top = (y + 1) * 255;
                    sand = 0;
                }
                bottom = y + 1;
                units = 0;
                last = -1;
                loose = false;
            }
        }

        void Settle(int2 column, int bottom, int last, int units, ref int2 touched)
        {
            // Hedefler yazılabilir değilse (hiç üretilmemiş chunk) kum yerinde kalır.
            for (int y = bottom; y <= last; y++)
                if (voxels.chunks[voxels.ChunkIndex(new int3(column.x, y, column.y) >> 5)].state != ChunkState.Stored) return;
            for (int y = bottom; y <= last; y++)
            {
                var h = voxels.chunks[voxels.ChunkIndex(new int3(column.x, y, column.y) >> 5)];
                int at = VoxelAccess.Local(column.x & 31, y & 31, column.y & 31);
                byte fill = (byte)math.clamp(units - (y - bottom) * 255, 0, 255);
                if (h.fill[at] == fill) continue;
                h.fill[at] = fill;
                h.mat[at] = VoxelMaterial.Sand;
                touched = new int2(math.min(touched.x, y), math.max(touched.y, y));
            }
        }
    }

    /// <summary>Her sütundan 8 komşusuna gidecek miktar (hızıyla birlikte).</summary>
    [BurstCompile]
    public struct SandFlowJob : IJobParallelFor
    {
        public SandGrid grid;
        [ReadOnly] public NativeArray<int> list;
        [ReadOnly] public NativeArray<byte> working;   // bu adımda işlenen karolar
        [ReadOnly] public NativeArray<int> surface, run;
        [NativeDisableParallelForRestriction] public NativeArray<float> flow;
        public float gain, limit, damping, resting, moving;   // resting/moving: komşuya göre tutulan fark (birim)

        public void Execute(int n)
        {
            int2 first = grid.First(list[n]), size = grid.Size;
            for (int z = 0; z < SandGrid.Tile; z++)
            for (int x = 0; x < SandGrid.Tile; x++)
            {
                var c = first + new int2(x, z);
                int i = grid.Index(c);
                int h = surface[i];
                float total = 0;
                for (int k = 0; k < 8; k++)
                {
                    int2 other = c + SandGrid.Offset(k);
                    float q = 0;
                    if (run[i] > 0 && math.all(other >= 0) && math.all(other < size)
                        && working[other.x / SandGrid.Tile + grid.tiles.x * (other.y / SandGrid.Tile)] != 0)
                    {
                        float dist = (k & 1) == 0 ? 1f : 1.41421f;
                        float before = flow[i * 8 + k];
                        // Duran kum daha dik durur; akmaya başlayınca biraz daha yatığa kadar gider.
                        float drop = h - surface[grid.Index(other)] - (before >= 1f ? moving : resting) * dist;
                        q = math.clamp(before * damping + gain * drop / dist, 0, limit);
                    }
                    flow[i * 8 + k] = q;
                    total += q;
                }
                if (total <= run[i] || total <= 0) continue;
                for (int k = 0; k < 8; k++) flow[i * 8 + k] *= run[i] / total;
            }
        }
    }

    /// <summary>Kabın içinde kalan boşluk kadar giriş kabul edilir.</summary>
    [BurstCompile]
    public struct SandGateJob : IJobParallelFor
    {
        public SandGrid grid;
        [ReadOnly] public NativeArray<int> list;
        [ReadOnly] public NativeArray<int> surface, container;
        [ReadOnly] public NativeArray<float> flow;
        [NativeDisableParallelForRestriction] public NativeArray<float> accept;

        public void Execute(int n)
        {
            int2 first = grid.First(list[n]), size = grid.Size;
            for (int z = 0; z < SandGrid.Tile; z++)
            for (int x = 0; x < SandGrid.Tile; x++)
            {
                var c = first + new int2(x, z);
                int i = grid.Index(c);
                float incoming = 0;
                for (int k = 0; k < 8; k++)
                {
                    int2 other = c + SandGrid.Offset(k);
                    if (math.all(other >= 0) && math.all(other < size)) incoming += flow[grid.Index(other) * 8 + (k + 4) % 8];
                }
                float room = math.max(0, container[i] - surface[i]);
                accept[i] = incoming > room ? room / incoming : 1f;
            }
        }
    }

    [BurstCompile]
    public struct SandLimitJob : IJobParallelFor
    {
        public SandGrid grid;
        [ReadOnly] public NativeArray<int> list;
        [ReadOnly] public NativeArray<float> accept;
        [NativeDisableParallelForRestriction] public NativeArray<float> flow;

        public void Execute(int n)
        {
            int2 first = grid.First(list[n]), size = grid.Size;
            for (int z = 0; z < SandGrid.Tile; z++)
            for (int x = 0; x < SandGrid.Tile; x++)
            {
                var c = first + new int2(x, z);
                int i = grid.Index(c);
                for (int k = 0; k < 8; k++)
                {
                    int2 other = c + SandGrid.Offset(k);
                    if (math.all(other >= 0) && math.all(other < size)) flow[i * 8 + k] *= accept[grid.Index(other)];
                }
            }
        }
    }

    /// <summary>Akışı yüksekliklere işler. Giden ve gelen aynı sayıdan yuvarlandığı için kum korunur.</summary>
    [BurstCompile]
    public struct SandApplyJob : IJobParallelFor
    {
        public SandGrid grid;
        [ReadOnly] public NativeArray<int> list;
        [ReadOnly] public NativeArray<float> flow;
        [NativeDisableParallelForRestriction] public NativeArray<int> surface, run, delta;

        public void Execute(int n)
        {
            int2 first = grid.First(list[n]), size = grid.Size;
            for (int z = 0; z < SandGrid.Tile; z++)
            for (int x = 0; x < SandGrid.Tile; x++)
            {
                var c = first + new int2(x, z);
                int i = grid.Index(c);
                int change = 0;
                for (int k = 0; k < 8; k++)
                {
                    int2 other = c + SandGrid.Offset(k);
                    if (math.any(other < 0) || math.any(other >= size)) continue;
                    change += (int)flow[grid.Index(other) * 8 + (k + 4) % 8] - (int)flow[i * 8 + k];
                }
                if (change == 0) continue;
                surface[i] += change;
                run[i] = math.max(0, run[i] + change);
                delta[i] += change;
            }
        }
    }

    /// <summary>Değişen sütunları voxellere yazar.</summary>
    [BurstCompile]
    public unsafe struct SandWriteJob : IJobParallelFor
    {
        public VoxelAccess voxels;
        public SandGrid grid;
        [ReadOnly] public NativeArray<int> list;
        [ReadOnly] public NativeArray<int> surface;
        [NativeDisableParallelForRestriction] public NativeArray<int> delta;
        public NativeArray<SandChange> changes;

        public void Execute(int n)
        {
            int2 first = grid.First(list[n]);
            var change = new SandChange { low = int.MaxValue, high = -1 };
            for (int z = 0; z < SandGrid.Tile; z++)
            for (int x = 0; x < SandGrid.Tile; x++)
            {
                var c = first + new int2(x, z);
                int i = grid.Index(c);
                int d = delta[i];
                if (d == 0) continue;
                delta[i] = 0;
                int now = surface[i], before = now - d;
                int from = math.min(now, before) / 255, to = (math.max(now, before) - 1) / 255;
                for (int y = from; y <= to; y++)
                {
                    var h = voxels.chunks[voxels.ChunkIndex(new int3(c.x, y, c.y) >> 5)];
                    int at = VoxelAccess.Local(c.x & 31, y & 31, c.y & 31);
                    h.fill[at] = (byte)math.clamp(now - y * 255, 0, 255);
                    h.mat[at] = VoxelMaterial.Sand;
                }
                change.low = math.min(change.low, from);
                change.high = math.max(change.high, to);
                // Kenara yakın değişiklik komşu chunk'ın mesh'ini de etkiler.
                change.border |= (x < 3 ? 1 : 0) | (x >= SandGrid.Tile - 3 ? 2 : 0) | (z < 3 ? 4 : 0) | (z >= SandGrid.Tile - 3 ? 8 : 0);
                if (d > 0)
                {
                    change.moved += d;
                    change.at = voxels.Center(new int3(c.x, to, c.y));
                }
            }
            changes[n] = change;
        }
    }

    public struct SandChange
    {
        public int low, high;   // değişen voxel yükseklikleri
        public int border;
        public float moved;     // gelen kum (birim)
        public float3 at;
    }
}
