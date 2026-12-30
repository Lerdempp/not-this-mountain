using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace BDY
{
    /// <summary>
    /// Kaya, kaya üzerinden zemine (ya da derindeki dolu chunk'lara) bağlıysa sağlamdır. Bağlı değilse
    /// alt yüzünün bir kısmı dolu malzemeye oturmalıdır; o da yoksa tek parça olarak araziden çıkarılır.
    /// Taş sayılmayacak kadar küçük kırıntılar moloz olup dökülür.
    /// </summary>
    [BurstCompile]
    public unsafe struct RockCollapseJob : IJob
    {
        const int Mountain = 1_000_000;   // bundan büyük kütle dağın kendisidir (voxel)

        public VoxelAccess voxels;
        [ReadOnly] public NativeArray<int3x2> regions;
        public float support;
        public int smallest;              // bundan küçük kütle kaya objesi olmaz (voxel)
        /// <summary>Voxelleri değişen chunk'lar.</summary>
        public NativeList<int> changed;
        /// <summary>Kopan kütlelerin voxelleri; ends her kütlenin bittiği sırayı tutar.</summary>
        public NativeList<int3> cells;
        public NativeList<byte> fills;
        public NativeList<int> ends;

        public void Execute()
        {
            var seen = new NativeHashMap<int, int>(4096, Allocator.Temp);   // voxel -> gezildiği kütle
            var stack = new NativeList<int3>(256, Allocator.Temp);
            var body = new NativeList<int3>(256, Allocator.Temp);
            int id = 0;
            for (int r = 0; r < regions.Length; r++)
            {
                int3 a = regions[r].c0, b = regions[r].c1;
                for (int cy = a.y >> 5; cy <= b.y >> 5; cy++)
                for (int cz = a.z >> 5; cz <= b.z >> 5; cz++)
                for (int cx = a.x >> 5; cx <= b.x >> 5; cx++)
                {
                    var h = voxels.chunks[voxels.ChunkIndex(new int3(cx, cy, cz))];
                    if (h.state != ChunkState.Stored) continue;
                    int3 first = new int3(cx, cy, cz) * VoxelAccess.Size;
                    int3 low = math.max(a - first, 0), high = math.min(b - first, VoxelAccess.Size - 1);
                    for (int y = low.y; y <= high.y; y++)
                    for (int z = low.z; z <= high.z; z++)
                    for (int x = low.x; x <= high.x; x++)
                    {
                        int i = VoxelAccess.Local(x, y, z);
                        if (h.fill[i] == 0 || h.mat[i] != VoxelMaterial.Rock) continue;
                        var g = first + new int3(x, y, z);
                        // Her kütlenin en az bir alt yüzü vardır; aramaya yalnız oradan başlanır.
                        if (IsRock(g - new int3(0, 1, 0)) || seen.ContainsKey(Key(g))) continue;
                        if (Floats(g, ++id, seen, stack, body)) Remove(body);
                    }
                }
            }
        }

        static int3 Side(int k)
        {
            switch (k)
            {
                case 0: return new int3(0, 1, 0);
                case 1: return new int3(1, 0, 0);
                case 2: return new int3(-1, 0, 0);
                case 3: return new int3(0, 0, 1);
                case 4: return new int3(0, 0, -1);
                default: return new int3(0, -1, 0);   // en son eklenir, ilk gezilir: zemine çabuk inilir
            }
        }

        int Key(int3 g)
        {
            int3 size = voxels.VoxelDims;
            return g.x + size.x * (g.z + size.z * g.y);
        }

        bool IsRock(int3 g)
        {
            if (!voxels.Inside(g)) return false;
            var h = voxels.chunks[voxels.ChunkIndex(g >> 5)];
            if (h.state != ChunkState.Stored) return false;
            int i = VoxelAccess.Local(g.x & 31, g.y & 31, g.z & 31);
            return h.fill[i] > 0 && h.mat[i] == VoxelMaterial.Rock;
        }

        bool Floats(int3 start, int id, NativeHashMap<int, int> seen, NativeList<int3> stack, NativeList<int3> body)
        {
            stack.Clear();
            body.Clear();
            seen.Add(Key(start), id);
            stack.Add(start);
            while (stack.Length > 0)
            {
                var c = stack[stack.Length - 1];
                stack.RemoveAt(stack.Length - 1);
                body.Add(c);
                if (c.y == 0 || body.Length > Mountain) return false;
                for (int k = 0; k < 6; k++)
                {
                    var n = c + Side(k);
                    if (!voxels.Inside(n)) continue;
                    if (voxels.chunks[voxels.ChunkIndex(n >> 5)].state == ChunkState.Solid) return false;
                    if (!IsRock(n)) continue;
                    if (seen.TryGetValue(Key(n), out int other))
                    {
                        // Başka aramada görülen kaya yarıda bırakılmıştır: zemine bağlı çıkmıştı.
                        if (other != id) return false;
                        continue;
                    }
                    seen.Add(Key(n), id);
                    stack.Add(n);
                }
            }

            int faces = 0, held = 0;
            for (int i = 0; i < body.Length; i++)
            {
                var below = body[i] - new int3(0, 1, 0);
                if (IsRock(below)) continue;
                faces++;
                if (voxels.Read(below) >= 128) held++;
            }
            return held < support * faces;
        }

        void Remove(NativeList<int3> body)
        {
            bool stone = body.Length >= smallest;
            for (int n = 0; n < body.Length; n++)
            {
                var g = body[n];
                int ci = voxels.ChunkIndex(g >> 5);
                var h = voxels.chunks[ci];
                int i = VoxelAccess.Local(g.x & 31, g.y & 31, g.z & 31);
                if (stone)
                {
                    cells.Add(g);
                    fills.Add(h.fill[i]);
                    h.fill[i] = 0;
                    h.mat[i] = VoxelMaterial.Sand;
                }
                else h.mat[i] = VoxelMaterial.Rubble;
                if (!changed.Contains(ci)) changed.Add(ci);
            }
            if (stone) ends.Add(cells.Length);
        }
    }
}
