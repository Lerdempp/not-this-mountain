using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace BDY
{
    /// <summary>Desteği kalmayan kayanın moloza dönüşmesi (kurallar RockCollapseJob.cs'te).</summary>
    public partial class VoxelWorld
    {
        const float RockSupport = 0.3f;    // alt yüzünün en az bu kadarı bir şeye oturmalı

        // Kayaları yeniden denetlenecek kutular (voxel: en küçük, en büyük).
        readonly HashSet<int3x2> looseRocks = new HashSet<int3x2>();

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
            new RockCollapseJob { voxels = access, regions = regions, support = RockSupport, changed = changed }.Run();
            foreach (int ci in changed)
            {
                modified.Add(ci);
                Wake(ci);
            }
            changed.Dispose();
            regions.Dispose();
        }
    }
}
