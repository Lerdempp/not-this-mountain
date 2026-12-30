using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace BDY
{
    // Kaya objesinin her kürek vuruşunda yinelenen hesapları. İri kayada on binlerce voxel gezilir;
    // Burst'süz hâli vuruş başına yaklaşık 30 ms sürüp oyunu takıyordu.

    /// <summary>Toplam birim ve ağırlık merkezi (voxel).</summary>
    [BurstCompile]
    struct RockCentreJob : IJob
    {
        [ReadOnly] public NativeArray<byte> fill;
        public int3 size;
        public NativeReference<double4> sum;   // xyz: ağırlıklı toplam, w: birim

        public void Execute()
        {
            double4 total = 0;
            int i = 0;
            for (int z = 0; z < size.z; z++)
            for (int y = 0; y < size.y; y++)
            for (int x = 0; x < size.x; x++, i++)
                if (fill[i] != 0) total += new double4(x, y, z, 1) * fill[i];
            sum.Value = total;
        }
    }

    /// <summary>Noktaya en yakın voxellerden başlayarak budget kadar koparır.</summary>
    [BurstCompile]
    struct RockChipJob : IJob
    {
        struct Near
        {
            public float distance;
            public int cell;
        }

        struct Nearest : IComparer<Near>
        {
            public int Compare(Near a, Near b) => a.distance != b.distance ? a.distance.CompareTo(b.distance) : a.cell.CompareTo(b.cell);
        }

        public NativeArray<byte> fill;
        public int3 size;
        public float3 point;
        public long budget;
        public NativeReference<long> taken;

        public void Execute()
        {
            var cells = new NativeList<Near>(fill.Length, Allocator.Temp);
            int i = 0;
            for (int z = 0; z < size.z; z++)
            for (int y = 0; y < size.y; y++)
            for (int x = 0; x < size.x; x++, i++)
                if (fill[i] != 0) cells.AddNoResize(new Near { distance = math.distancesq(new float3(x, y, z) + 0.5f, point), cell = i });
            cells.Sort(new Nearest());

            long sum = 0;
            for (int n = 0; n < cells.Length && sum < budget; n++)
            {
                int cell = cells[n].cell, take = (int)math.min(fill[cell], budget - sum);
                fill[cell] = (byte)(fill[cell] - take);
                sum += take;
            }
            taken.Value = sum;
        }
    }

    /// <summary>Birbirine yüzden bağlı parçalar: cells art arda dizilir, ends her parçanın bittiği sıradır.</summary>
    [BurstCompile]
    struct RockPartsJob : IJob
    {
        [ReadOnly] public NativeArray<byte> fill;
        public int3 size;
        public NativeList<int> cells, ends;

        public void Execute()
        {
            var seen = new NativeArray<bool>(fill.Length, Allocator.Temp);
            for (int start = 0; start < fill.Length; start++)
            {
                if (seen[start] || fill[start] == 0) continue;
                seen[start] = true;
                // Eklenen voxeller aynı listede sırasını bekler.
                int next = cells.Length;
                cells.Add(start);
                while (next < cells.Length)
                {
                    int i = cells[next++];
                    int x = i % size.x, y = i / size.x % size.y, z = i / (size.x * size.y);
                    if (x > 0) Visit(i - 1, seen);
                    if (x < size.x - 1) Visit(i + 1, seen);
                    if (y > 0) Visit(i - size.x, seen);
                    if (y < size.y - 1) Visit(i + size.x, seen);
                    if (z > 0) Visit(i - size.x * size.y, seen);
                    if (z < size.z - 1) Visit(i + size.x * size.y, seen);
                }
                ends.Add(cells.Length);
            }
        }

        void Visit(int i, NativeArray<bool> seen)
        {
            if (seen[i] || fill[i] == 0) return;
            seen[i] = true;
            cells.Add(i);
        }
    }

    /// <summary>Her yöndeki en uç köşe: planes (yön, uzaklık), tips köşenin sırası.</summary>
    [BurstCompile]
    struct RockHullJob : IJob
    {
        [ReadOnly] public NativeArray<float3> vertices;
        public NativeArray<float4> planes;
        public NativeArray<int> tips;

        public void Execute()
        {
            for (int d = 0; d < planes.Length; d++)
            {
                float y = 1f - 2f * (d + 0.5f) / planes.Length;
                float r = math.sqrt(1f - y * y), a = d * 2.39996f;
                var direction = new float3(math.cos(a) * r, y, math.sin(a) * r);
                float best = float.MinValue;
                int tip = -1;
                for (int i = 0; i < vertices.Length; i++)
                {
                    float along = math.dot(vertices[i], direction);
                    if (along <= best) continue;
                    best = along;
                    tip = i;
                }
                tips[d] = tip;
                planes[d] = new float4(direction, best);
            }
        }
    }
}
