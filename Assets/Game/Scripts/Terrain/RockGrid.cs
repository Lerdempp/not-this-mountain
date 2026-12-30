using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace BDY
{
    /// <summary>
    /// Araziden kopmuş bir kayanın voxelleri (doluluk 0-255). Kenarlarda en az bir boş voxel kalır.
    /// Konumlar ızgara voxeli birimindedir: (i + 0,5) i'nci voxelin ortasıdır.
    /// </summary>
    public class RockGrid : IDisposable
    {
        public const int Padding = 2;

        public readonly int3 size;
        public NativeArray<byte> fill;

        public RockGrid(int3 size)
        {
            this.size = size;
            fill = new NativeArray<byte>(size.x * size.y * size.z, Allocator.Persistent);
        }

        public int Index(int3 c) => c.x + size.x * (c.y + size.y * c.z);
        public int3 Coord(int i) => new int3(i % size.x, i / size.x % size.y, i / (size.x * size.y));

        public long Units() => (long)Sum().w;

        double4 Sum()
        {
            using var sum = new NativeReference<double4>(Allocator.TempJob);
            new RockCentreJob { fill = fill, size = size, sum = sum }.Run();
            return sum.Value;
        }

        /// <summary>Ağırlık merkezi.</summary>
        public float3 Centre()
        {
            var sum = Sum();
            return sum.w > 0 ? (float3)(sum.xyz / sum.w) + 0.5f : (float3)size * 0.5f;
        }

        /// <summary>Noktaya en yakın voxellerden başlayarak budget kadar koparır; koparılanı döndürür.</summary>
        public long Chip(float3 point, long budget)
        {
            using var taken = new NativeReference<long>(Allocator.TempJob);
            new RockChipJob { fill = fill, size = size, point = point, budget = budget, taken = taken }.Run();
            return taken.Value;
        }

        /// <summary>Birbirine yüzden bağlı parçalar.</summary>
        public List<List<int>> Parts()
        {
            using var cells = new NativeList<int>(Allocator.TempJob);
            using var ends = new NativeList<int>(Allocator.TempJob);
            new RockPartsJob { fill = fill, size = size, cells = cells, ends = ends }.Run();
            var parts = new List<List<int>>();
            int start = 0;
            foreach (int end in ends)
            {
                parts.Add(new List<int>(cells.AsArray().GetSubArray(start, end - start).ToArray()));
                start = end;
            }
            return parts;
        }

        /// <summary>Kırılma: rastgele çekirdeklere göre birkaç iri parça (hacim korunur).</summary>
        public List<List<int>> Shatter(int pieces, uint seed)
        {
            var cells = new List<int>();
            for (int i = 0; i < fill.Length; i++)
                if (fill[i] > 0) cells.Add(i);
            var random = new Unity.Mathematics.Random(seed | 1);
            var seeds = new float3[pieces];
            // Çekirdekler birbirinden uzak seçilir: biri rastgele, sonrakiler en uzak adaylardan.
            seeds[0] = Coord(cells[random.NextInt(cells.Count)]);
            for (int s = 1; s < pieces; s++)
            {
                float best = -1;
                for (int trial = 0; trial < 12; trial++)
                {
                    float3 candidate = Coord(cells[random.NextInt(cells.Count)]);
                    float nearest = float.MaxValue;
                    for (int k = 0; k < s; k++) nearest = math.min(nearest, math.distancesq(candidate, seeds[k]));
                    if (nearest <= best) continue;
                    best = nearest;
                    seeds[s] = candidate;
                }
            }
            var parts = new List<List<int>>();
            for (int s = 0; s < pieces; s++) parts.Add(new List<int>());
            foreach (int i in cells)
            {
                float3 p = Coord(i);
                int nearest = 0;
                for (int s = 1; s < pieces; s++)
                    if (math.distancesq(p, seeds[s]) < math.distancesq(p, seeds[nearest])) nearest = s;
                parts[nearest].Add(i);
            }
            parts.RemoveAll(part => part.Count == 0);
            return parts;
        }

        /// <summary>Verilen voxelleri kendi ızgarasına alır; offset eski ızgaradaki köşesidir.</summary>
        public RockGrid Cut(List<int> cells, out int3 offset)
        {
            int3 min = int.MaxValue, max = int.MinValue;
            foreach (int i in cells)
            {
                int3 c = Coord(i);
                min = math.min(min, c);
                max = math.max(max, c);
            }
            offset = min - Padding;
            var part = new RockGrid(max - min + 1 + 2 * Padding);
            foreach (int i in cells) part.fill[part.Index(Coord(i) - offset)] = fill[i];
            return part;
        }

        public void Dispose()
        {
            if (fill.IsCreated) fill.Dispose();
        }
    }

    /// <summary>Araziden bu adımda kopan kaya: ızgaranın (0,0,0) voxeli dünyada min'dedir.</summary>
    public struct DetachedRock
    {
        public int3 min;
        public RockGrid grid;
    }
}
