using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace BDY
{
    /// <summary>
    /// Desteği kalmayan kayanın araziden kopması (kurallar RockCollapseJob.cs'te) ve kopan kayanın
    /// arazide kapladığı yer.
    /// </summary>
    public unsafe partial class VoxelWorld
    {
        const float RockSupport = 0.45f;       // alt yüzünün en az bu kadarı bir şeye oturmalı
        public const float SmallestBoulder = 0.2f;   // m³

        /// <summary>Kopmuş, henüz sahneye konmamış kayalar; alan temizler.</summary>
        public readonly List<DetachedRock> fallen = new List<DetachedRock>();
        /// <summary>Araziden kopmuş ama henüz kazılıp alınmamış kaya (birim). Yüzdeye sayılmaz.</summary>
        public long DetachedUnits { get; private set; }

        // Kayaları yeniden denetlenecek kutular (voxel: en küçük, en büyük).
        readonly HashSet<int3x2> looseRocks = new HashSet<int3x2>();
        readonly HashSet<int> stampedChunks = new HashSet<int>();

        /// <summary>Kopmuş kayadan kazılan artık dağdan ayrılmıştır.</summary>
        public void RemoveDetached(long units)
        {
            DetachedUnits -= units;
            RemovedUnits += units;
        }

        /// <summary>Kayıttan dönen kaya objeleri: hacimleri arazide değil, objededir.</summary>
        public void AddDetached(long units) => DetachedUnits += units;

        /// <summary>Kutudaki kayaların desteği bir sonraki kum adımında denetlenir (voxel).</summary>
        public void CheckRocks(int3 min, int3 max) =>
            looseRocks.Add(new int3x2(math.max(min, 0), math.min(max, access.VoxelDims - 1)));

        void CheckRocksInTile(int t)
        {
            int2 first = grid.First(t);
            CheckRocks(new int3(first.x, 0, first.y), new int3(first.x + SandGrid.Tile - 1, access.VoxelDims.y - 1, first.y + SandGrid.Tile - 1));
        }

        /// <summary>Voxellere yazar; yalnız kum ve mesh işleri beklemiyorken çağrılır.</summary>
        void CollapseRocks()
        {
            if (looseRocks.Count == 0) return;
            var regions = new NativeArray<int3x2>(looseRocks.Count, Allocator.TempJob);
            int n = 0;
            foreach (var region in looseRocks) regions[n++] = region;
            looseRocks.Clear();

            var changed = new NativeList<int>(Allocator.TempJob);
            var cells = new NativeList<int3>(Allocator.TempJob);
            var fills = new NativeList<byte>(Allocator.TempJob);
            var ends = new NativeList<int>(Allocator.TempJob);
            new RockCollapseJob
            {
                voxels = access, regions = regions, support = RockSupport,
                smallest = (int)(SmallestBoulder / (access.voxel * access.voxel * access.voxel)),
                changed = changed, cells = cells, fills = fills, ends = ends,
            }.Run();

            int start = 0;
            foreach (int end in ends)
            {
                int3 min = int.MaxValue, max = int.MinValue;
                for (int i = start; i < end; i++)
                {
                    min = math.min(min, cells[i]);
                    max = math.max(max, cells[i]);
                }
                min -= RockGrid.Padding;
                var rock = new RockGrid(max - min + 1 + RockGrid.Padding);
                for (int i = start; i < end; i++)
                {
                    rock.fill[rock.Index(cells[i] - min)] = fills[i];
                    DetachedUnits += fills[i];
                }
                fallen.Add(new DetachedRock { min = min, grid = rock });
                RemeshBox(min, min + rock.size - 1, dirty);
                start = end;
            }

            foreach (int ci in changed)
            {
                Modify(ci);
                Wake(ci);
            }
            Flush();

            changed.Dispose();
            cells.Dispose();
            fills.Dispose();
            ends.Dispose();
            regions.Dispose();
        }

        /// <summary>
        /// Voxel kutusunun görüntüsünü etkilediği chunk'lar yeniden çizilir. Boşluk doldurma yukarı
        /// aşağı 6 voxel öteden etkilenir.
        /// </summary>
        void RemeshBox(int3 min, int3 max, HashSet<int> remesh)
        {
            int3 a = (min - new int3(2, 6, 2)) >> 5, b = (max + new int3(2, 6, 2)) >> 5;
            for (int y = a.y; y <= b.y; y++)
            for (int z = a.z; z <= b.z; z++)
            for (int x = a.x; x <= b.x; x++)
                Remesh(new int3(x, y, z), remesh);
        }

        /// <summary>
        /// Kaya objesinin yerini işaretler (eski işaretini kaldırarak). hull ve bounds kayanın ağırlık
        /// merkezine göredir; position o merkezin dünyadaki yeridir.
        /// </summary>
        public void Stamp(NativeArray<float4> hull, float3 boundsCentre, float3 boundsHalf,
            float3 position, quaternion rotation, NativeList<int3> stamped)
        {
            CompleteSand();
            Clear(stamped);

            var turn = new float3x3(rotation);
            float3 centre = position + math.mul(turn, boundsCentre);
            float3 extent = math.abs(turn.c0) * boundsHalf.x + math.abs(turn.c1) * boundsHalf.y +
                            math.abs(turn.c2) * boundsHalf.z + access.voxel;
            int3 min = math.max((int3)math.floor((centre - extent - access.origin) / access.voxel), 0);
            int3 max = math.min((int3)math.floor((centre + extent - access.origin) / access.voxel), access.VoxelDims - 1);
            if (math.all(min <= max))
            {
                for (int y = min.y >> 5; y <= max.y >> 5; y++)
                for (int z = min.z >> 5; z <= max.z >> 5; z++)
                for (int x = min.x >> 5; x <= max.x >> 5; x++)
                {
                    int ci = access.ChunkIndex(new int3(x, y, z));
                    if (chunks[ci].state == ChunkState.Air) Materialize(ci);
                }
                new RockStampJob
                {
                    voxels = access, hull = hull, position = position,
                    inverse = math.inverse(rotation), min = min, max = max, stamped = stamped,
                }.Run();
                foreach (var g in stamped) stampedChunks.Add(access.ChunkIndex(g >> 5));
            }
            WakeStamped();
        }

        public void Unstamp(NativeList<int3> stamped)
        {
            CompleteSand();
            Clear(stamped);
            WakeStamped();
        }

        void Clear(NativeList<int3> stamped)
        {
            foreach (var g in stamped)
            {
                int ci = access.ChunkIndex(g >> 5);
                var h = chunks[ci];
                int at = VoxelAccess.Local(g.x & 31, g.y & 31, g.z & 31);
                if (h.mat[at] == VoxelMaterial.Boulder) h.mat[at] = VoxelMaterial.Sand;
                stampedChunks.Add(ci);
            }
            stamped.Clear();
        }

        void WakeStamped()
        {
            foreach (int ci in stampedChunks)
            {
                Modify(ci);
                Wake(ci);
            }
            stampedChunks.Clear();
        }
    }
}
