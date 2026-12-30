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
    /// Voxellerden sütun durumunu çıkarır. Altı boş kalan kalın kum blok hâlinde inmez: her adımda asılı kısmın
    /// altından ve üstünden biraz kum kopup alttaki yığına dökülür. Sütunlar farklı hızda boşalır, asılı
    /// tabaka tek parça kalmaz, ufalanır. İnce kalan tabaka ise olduğu gibi aşağı kayar; yerinde
    /// inceltilirse kalın tarafa doğru çekiliyormuş gibi görünür.
    /// </summary>
    [BurstCompile]
    public unsafe struct SandReadJob : IJobParallelFor
    {
        const int InstantGap = 255;   // bir voxele kadar boşluk hemen kapanır, gözle görülmez

        public VoxelAccess voxels;
        public HillShape hill;
        public SandGrid grid;
        public float seconds;         // bu adımın canlandırdığı süre
        public float speed;           // dökülme hızı (birim/sn)
        public float gain;            // asılı kum çoksa hızlanma (1/sn)
        public float thin;            // bundan az asılı kum tabaka olarak düşer (birim)
        public float phase;           // sütun hızlarını zamanla değiştirir
        public int tick;              // tanecik gösterilecek sütunları gezdirir
        [ReadOnly] public NativeArray<int> list;
        [NativeDisableParallelForRestriction] public NativeArray<int> surface, run, container;
        public NativeArray<SandRead> results;
        public NativeQueue<SandDrop>.ParallelWriter drops;

        public void Execute(int n)
        {
            int t = list[n];
            int2 first = grid.First(t);
            var result = new SandRead { low = int.MaxValue, high = -1 };
            for (int z = 0; z < SandGrid.Tile; z++)
            for (int x = 0; x < SandGrid.Tile; x++)
            {
                var column = first + new int2(x, z);
                int i = grid.Index(column);
                result.changed = false;
                Column(column, ref result, out int top, out int sand);
                if (result.changed)
                    result.border |= (x < 3 ? 1 : 0) | (x >= SandGrid.Tile - 3 ? 2 : 0) | (z < 3 ? 4 : 0) | (z >= SandGrid.Tile - 3 ? 8 : 0);
                surface[i] = top;
                run[i] = sand;
                float3 centre = voxels.Center(new int3(column.x, 0, column.y));
                container[i] = (int)math.round(hill.Height(centre.x, centre.z) / voxels.voxel * 255f);
            }
            results[n] = result;
        }

        void Column(int2 column, ref SandRead result, out int top, out int sand)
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
                bool barrier = y == height;
                if (!barrier)
                {
                    var h = voxels.chunks[voxels.ChunkIndex(new int3(column.x, y, column.y) >> 5)];
                    if (h.state == ChunkState.Stored)
                    {
                        int at = VoxelAccess.Local(column.x & 31, y & 31, column.y & 31);
                        fill = h.fill[at];
                        mat = h.mat[at];
                        // Moloz kum gibi dökülür; sağlam kaya ve kaya objesinin yeri engeldir.
                        barrier = mat == VoxelMaterial.Boulder || fill > 0 && mat == VoxelMaterial.Rock;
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
                    top = bottom * 255 + units;
                    sand = units;
                    // Dökülen sütun yana akmaz; üstü, en üstteki kumun olduğu yerdir.
                    if (loose && Fall(column, bottom, last, units, ref result, out int hangingTop))
                    {
                        top = hangingTop;
                        sand = 0;
                    }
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

        /// <summary>Asılı kumu bir adım döker. Sütun hâlâ dökülüyorsa true.</summary>
        bool Fall(int2 column, int bottom, int last, int units, ref SandRead result, out int top)
        {
            top = 0;
            // Hedefler yazılabilir değilse (hiç üretilmemiş chunk) kum yerinde kalır.
            for (int y = bottom; y <= last; y++)
                if (voxels.chunks[voxels.ChunkIndex(new int3(column.x, y, column.y) >> 5)].state != ChunkState.Stored) return false;

            int p = bottom;   // yığının ilk dolmamış voxeli
            while (p < last && Get(column, p) == 255) p++;
            int pile = (p - bottom) * 255 + Get(column, p);
            int hanging = units - pile;
            if (hanging <= 0) return false;

            int missing = (last - bottom) * 255 - (units - Get(column, last));
            if (missing <= InstantGap)
            {
                for (int y = bottom; y <= last; y++)
                {
                    int fill = math.clamp(units - (y - bottom) * 255, 0, 255);
                    if (Get(column, y) != fill) Set(column, y, fill, true, ref result);
                }
                return false;
            }

            float jitter = 1f + 0.4f * noise.snoise(new float3(column.x * 0.3f, column.y * 0.3f, phase));
            if (hanging <= thin)
            {
                DropSheet(column, bottom, p, last, hanging, (int)math.ceil(speed * seconds * math.max(jitter, 0.6f)), ref result, out top);
                return true;
            }
            int amount = math.min(hanging, (int)math.ceil((speed + gain * hanging) * seconds * math.max(jitter, 0.6f)));
            int fromTop = amount * 2 / 5;

            int detach = -1;
            bool rubble = false;
            for (int y = p + 1, left = amount - fromTop; left > 0; y++)
            {
                int take = math.min(Get(column, y), left);
                if (take == 0) continue;
                if (detach < 0)
                {
                    detach = y;
                    rubble = Material(column, y) == VoxelMaterial.Rubble;
                }
                Set(column, y, Get(column, y) - take, false, ref result);
                left -= take;
            }
            for (int y = last, left = fromTop; left > 0; y--)
            {
                int take = math.min(Get(column, y), left);
                if (take == 0) continue;
                Set(column, y, Get(column, y) - take, false, ref result);
                left -= take;
            }
            for (int y = p, left = amount; left > 0; y++)
            {
                int add = math.min(255 - Get(column, y), left);
                if (add == 0) continue;
                Set(column, y, Get(column, y) + add, true, ref result);
                left -= add;
            }

            int highest = last;
            while (highest > bottom && Get(column, highest) == 0) highest--;
            top = highest * 255 + Get(column, highest);
            result.falling = true;

            if (detach >= 0 && (column.x * 7 + column.y * 13 + tick) % 4 == 0)
            {
                float3 from = voxels.Center(new int3(column.x, detach, column.y));
                float landing = voxels.origin.y + (bottom * 255 + pile) / 255f * voxels.voxel;
                drops.Enqueue(new SandDrop { from = from, drop = math.max(from.y - landing, 0f), rubble = rubble });
            }
            return true;
        }

        /// <summary>
        /// p'nin üstündeki asılı tabakayı distance birim aşağı taşır. Sütunda voxel içindeki yer
        /// tutulmaz; tabakanın en alt voxeli üst kenarından dolu sayılır (tek voxelse alt kenarından,
        /// yoksa aynı voxelde takılıp kalır).
        /// </summary>
        void DropSheet(int2 column, int bottom, int p, int last, int hanging, int distance,
            ref SandRead result, out int top)
        {
            int low = p + 1;
            while (low < last && Get(column, low) == 0) low++;
            int from = low * 255 + (low == last ? 0 : 255 - Get(column, low));
            int pileTop = (p - bottom) * 255 + Get(column, p) + bottom * 255;
            int to = math.max(from - distance, pileTop);

            for (int y = low; y <= last; y++)
                if (Get(column, y) != 0) Set(column, y, 0, false, ref result);
            for (int y = to / 255, left = hanging; left > 0; y++)
            {
                // Yığına değdiyse pileTop'tan itibaren dolar; havadaysa to'dan.
                int room = math.min(255 - Get(column, y), (y + 1) * 255 - math.max(to, y * 255));
                int add = math.min(room, left);
                if (add <= 0) continue;
                Set(column, y, Get(column, y) + add, true, ref result);
                left -= add;
            }

            int highest = last;
            while (highest > bottom && Get(column, highest) == 0) highest--;
            top = highest * 255 + Get(column, highest);
            result.falling = true;

            if (to > pileTop && (column.x * 7 + column.y * 13 + tick) % 6 == 0)
            {
                float3 at = voxels.Center(new int3(column.x, to / 255, column.y));
                float landing = voxels.origin.y + pileTop / 255f * voxels.voxel;
                drops.Enqueue(new SandDrop { from = at, drop = math.max(at.y - landing, 0f) });
            }
        }

        ChunkHeader Chunk(int2 column, int y, out int at)
        {
            at = VoxelAccess.Local(column.x & 31, y & 31, column.y & 31);
            return voxels.chunks[voxels.ChunkIndex(new int3(column.x, y, column.y) >> 5)];
        }

        int Get(int2 column, int y)
        {
            var h = Chunk(column, y, out int at);
            return h.fill[at];
        }

        byte Material(int2 column, int y)
        {
            var h = Chunk(column, y, out int at);
            return h.mat[at];
        }

        void Set(int2 column, int y, int fill, bool sand, ref SandRead result)
        {
            var h = Chunk(column, y, out int at);
            h.fill[at] = (byte)fill;
            if (sand) h.mat[at] = VoxelMaterial.Sand;
            result.low = math.min(result.low, y);
            result.high = math.max(result.high, y);
            result.changed = true;
        }
    }

    public struct SandRead
    {
        public int low, high;   // değişen voxel yükseklikleri; yoksa (max, -1)
        public int border;
        public bool falling;    // karoda hâlâ dökülen kum var
        public bool changed;    // okunan son sütun değişti
    }

    /// <summary>Asılı kumdan kopan tanecikler (görüntü için).</summary>
    public struct SandDrop
    {
        public float3 from;
        public float drop;      // yığına kadar düşeceği yol (m)
        public bool rubble;
    }


    /// <summary>
    /// Bir karonun k yönündeki komşularını düz satır parçaları hâlinde gezer: parçanın bütün komşuları
    /// aynı karodadır. Böylece iç döngüde sınır denetimi kalmaz ve Burst onu vektörleştirir.
    /// </summary>
    public struct FlowSpans
    {
        readonly SandGrid grid;
        readonly int2 first, offset;
        int z, part;
        /// <summary>Parçanın ilk sütunu, komşusu, uzunluğu, karodaki x'i ve komşunun karosu.</summary>
        public int column, other, count, x, tile;

        public FlowSpans(SandGrid grid, int2 first, int k)
        {
            this.grid = grid;
            this.first = first;
            offset = SandGrid.Offset(k);
            z = 0;
            part = -1;
            column = other = count = x = tile = 0;
        }

        /// <summary>Sıradaki parça; dünya dışında kalan komşular atlanır.</summary>
        public bool Next()
        {
            while (z < SandGrid.Tile)
            {
                part++;
                if (part == 2 || part == 1 && offset.x == 0) { part = -1; z++; continue; }
                // Önce komşusu bu sütunluktaki karoda olanlar, sonra yandaki karoya bakan tek sütun.
                if (part == 0)
                {
                    x = math.max(-offset.x, 0);
                    count = SandGrid.Tile - math.abs(offset.x);
                }
                else
                {
                    x = offset.x > 0 ? SandGrid.Tile - 1 : 0;
                    count = 1;
                }
                int2 c = first + new int2(x, z), o = c + offset;
                if (math.any(o < 0) || math.any(o >= grid.Size)) continue;
                column = grid.Index(c);
                other = grid.Index(o);
                tile = o.x / SandGrid.Tile + grid.tiles.x * (o.y / SandGrid.Tile);
                return true;
            }
            return false;
        }

        /// <summary>Parçanın karo içindeki ilk sırası.</summary>
        public int Local => x + SandGrid.Tile * z;
    }

    /// <summary>
    /// Her sütundan 8 komşusuna gidecek miktar (hızıyla birlikte). Akış yön yön ayrı durur:
    /// k yönü, k * sütun sayısından başlar.
    /// </summary>
    [BurstCompile]
    public unsafe struct SandFlowJob : IJobParallelFor
    {
        public SandGrid grid;
        [ReadOnly] public NativeArray<int> list;
        [ReadOnly] public NativeArray<byte> working;   // bu adımda işlenen karolar
        [ReadOnly] public NativeArray<int> surface, run;
        [NativeDisableParallelForRestriction] public NativeArray<float> flow;
        public float gain, limit, damping, resting, moving;   // resting/moving: komşuya göre tutulan fark (birim)

        public void Execute(int n)
        {
            int2 first = grid.First(list[n]);
            var total = stackalloc float[SandGrid.Columns];
            UnsafeUtility.MemClear(total, SandGrid.Columns * sizeof(float));
            int* height = (int*)surface.GetUnsafeReadOnlyPtr(), sand = (int*)run.GetUnsafeReadOnlyPtr();
            float* all = (float*)flow.GetUnsafePtr();
            for (int k = 0; k < 8; k++)
            {
                float* q = all + (long)k * surface.Length;
                float dist = (k & 1) == 0 ? 1f : 1.41421f;
                var spans = new FlowSpans(grid, first, k);
                while (spans.Next())
                {
                    if (working[spans.tile] == 0) UnsafeUtility.MemClear(q + spans.column, spans.count * sizeof(float));
                    else Push(height + spans.column, height + spans.other, sand + spans.column, q + spans.column, total + spans.Local, spans.count, dist);
                }
            }
            for (int k = 0; k < 8; k++)
            for (int z = 0; z < SandGrid.Tile; z++)
            {
                int row = grid.Index(first + new int2(0, z));
                Share(sand + row, total + z * SandGrid.Tile, all + (long)k * surface.Length + row);
            }
        }

        void Push([NoAlias] int* height, [NoAlias] int* other, [NoAlias] int* sand, [NoAlias] float* flow, [NoAlias] float* total, int count, float dist)
        {
            float still = resting * dist, going = moving * dist;
            for (int i = 0; i < count; i++)
            {
                float before = flow[i];
                // Duran kum daha dik durur; akmaya başlayınca biraz daha yatığa kadar gider.
                float drop = height[i] - other[i] - math.select(still, going, before >= 1f);
                float q = math.clamp(before * damping + gain * drop / dist, 0, limit);
                q = math.select(0f, q, sand[i] > 0);
                flow[i] = q;
                total[i] += q;
            }
        }

        /// <summary>Sütun, içindeki kumdan fazlasını veremez.</summary>
        static void Share([NoAlias] int* sand, [NoAlias] float* total, [NoAlias] float* flow)
        {
            for (int i = 0; i < SandGrid.Tile; i++)
                flow[i] *= math.select(1f, sand[i] / total[i], total[i] > sand[i] & total[i] > 0f);
        }
    }

    /// <summary>Kabın içinde kalan boşluk kadar giriş kabul edilir.</summary>
    [BurstCompile]
    public unsafe struct SandGateJob : IJobParallelFor
    {
        public SandGrid grid;
        [ReadOnly] public NativeArray<int> list;
        [ReadOnly] public NativeArray<int> surface, container;
        [ReadOnly] public NativeArray<float> flow;
        [NativeDisableParallelForRestriction] public NativeArray<float> accept;

        public void Execute(int n)
        {
            int2 first = grid.First(list[n]);
            var incoming = stackalloc float[SandGrid.Columns];
            UnsafeUtility.MemClear(incoming, SandGrid.Columns * sizeof(float));
            float* all = (float*)flow.GetUnsafeReadOnlyPtr();
            for (int k = 0; k < 8; k++)
            {
                float* back = all + (long)((k + 4) % 8) * surface.Length;
                var spans = new FlowSpans(grid, first, k);
                while (spans.Next()) Add(back + spans.other, incoming + spans.Local, spans.count);
            }
            for (int z = 0; z < SandGrid.Tile; z++)
            {
                int row = grid.Index(first + new int2(0, z));
                Open((int*)container.GetUnsafeReadOnlyPtr() + row, (int*)surface.GetUnsafeReadOnlyPtr() + row,
                    incoming + z * SandGrid.Tile, (float*)accept.GetUnsafePtr() + row);
            }
        }

        static void Add([NoAlias] float* from, [NoAlias] float* to, int count)
        {
            for (int i = 0; i < count; i++) to[i] += from[i];
        }

        static void Open([NoAlias] int* container, [NoAlias] int* surface, [NoAlias] float* incoming, [NoAlias] float* accept)
        {
            for (int i = 0; i < SandGrid.Tile; i++)
            {
                float room = math.max(0, container[i] - surface[i]);
                accept[i] = math.select(1f, room / incoming[i], incoming[i] > room);
            }
        }
    }

    [BurstCompile]
    public unsafe struct SandLimitJob : IJobParallelFor
    {
        public SandGrid grid;
        [ReadOnly] public NativeArray<int> list;
        [ReadOnly] public NativeArray<float> accept;
        [NativeDisableParallelForRestriction] public NativeArray<float> flow;

        public void Execute(int n)
        {
            int2 first = grid.First(list[n]);
            float* open = (float*)accept.GetUnsafeReadOnlyPtr(), all = (float*)flow.GetUnsafePtr();
            for (int k = 0; k < 8; k++)
            {
                float* q = all + (long)k * accept.Length;
                var spans = new FlowSpans(grid, first, k);
                while (spans.Next()) Scale(open + spans.other, q + spans.column, spans.count);
            }
        }

        static void Scale([NoAlias] float* by, [NoAlias] float* flow, int count)
        {
            for (int i = 0; i < count; i++) flow[i] *= by[i];
        }
    }

    /// <summary>Akışı yüksekliklere işler. Giden ve gelen aynı sayıdan yuvarlandığı için kum korunur.</summary>
    [BurstCompile]
    public unsafe struct SandApplyJob : IJobParallelFor
    {
        public SandGrid grid;
        [ReadOnly] public NativeArray<int> list;
        [ReadOnly] public NativeArray<float> flow;
        [NativeDisableParallelForRestriction] public NativeArray<int> surface, run, delta;

        public void Execute(int n)
        {
            int2 first = grid.First(list[n]);
            var change = stackalloc int[SandGrid.Columns];
            UnsafeUtility.MemClear(change, SandGrid.Columns * sizeof(int));
            float* all = (float*)flow.GetUnsafeReadOnlyPtr();
            for (int k = 0; k < 8; k++)
            {
                float* outgoing = all + (long)k * surface.Length, back = all + (long)((k + 4) % 8) * surface.Length;
                var spans = new FlowSpans(grid, first, k);
                while (spans.Next()) Exchange(back + spans.other, outgoing + spans.column, change + spans.Local, spans.count);
            }
            for (int z = 0; z < SandGrid.Tile; z++)
            {
                int row = grid.Index(first + new int2(0, z));
                Settle(change + z * SandGrid.Tile, (int*)surface.GetUnsafePtr() + row, (int*)run.GetUnsafePtr() + row, (int*)delta.GetUnsafePtr() + row);
            }
        }

        static void Exchange([NoAlias] float* incoming, [NoAlias] float* outgoing, [NoAlias] int* change, int count)
        {
            for (int i = 0; i < count; i++) change[i] += (int)incoming[i] - (int)outgoing[i];
        }

        static void Settle([NoAlias] int* change, [NoAlias] int* surface, [NoAlias] int* run, [NoAlias] int* delta)
        {
            for (int i = 0; i < SandGrid.Tile; i++)
            {
                surface[i] += change[i];
                run[i] = math.max(0, run[i] + change[i]);
                delta[i] += change[i];
            }
        }
    }

    /// <summary>Karodaki en alçak ve en yüksek yüzey (birim).</summary>
    [BurstCompile]
    public struct SandRangeJob : IJobParallelFor
    {
        public SandGrid grid;
        [ReadOnly] public NativeArray<int> list;
        [ReadOnly] public NativeArray<int> surface;
        public NativeArray<int2> range;

        public void Execute(int n)
        {
            int2 first = grid.First(list[n]);
            int low = int.MaxValue, high = 0;
            for (int z = 0; z < SandGrid.Tile; z++)
            {
                int row = grid.Index(first + new int2(0, z));
                for (int i = row; i < row + SandGrid.Tile; i++)
                {
                    low = math.min(low, surface[i]);
                    high = math.max(high, surface[i]);
                }
            }
            range[n] = new int2(low, high);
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
                change.largest = math.max(change.largest, math.abs(d));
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
        public int largest;     // en çok değişen sütun (birim)
        public float moved;     // gelen kum (birim)
        public float3 at;
    }

    /// <summary>Karonun, görüntüsü henüz yenilenmemiş değişimlerinin toplamı.</summary>
    public struct PendingChange
    {
        public int low, high, border, largest;

        public static PendingChange None => new PendingChange { low = int.MaxValue, high = -1 };

        public void Add(SandChange change)
        {
            low = math.min(low, change.low);
            high = math.max(high, change.high);
            border |= change.border;
            largest += change.largest;
        }
    }
}
