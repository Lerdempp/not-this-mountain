using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace BDY
{
    [StructLayout(LayoutKind.Sequential)]
    public struct TerrainVertex
    {
        public float3 position;
        public float3 normal;
        public Color32 color;   // r: kaya oranı
    }

    /// <summary>Bir chunk'ın pürüzsüz yüzeyi (surface nets).</summary>
    [BurstCompile]
    public struct SurfaceNetsJob : IJob
    {
        const int P = VoxelAccess.Size + 4;   // her yanda iki komşu örnek
        const int C = P - 1;                  // hücre sayısı

        public VoxelAccess voxels;
        public int chunk;
        public NativeList<TerrainVertex> vertices;
        public NativeList<int> indices;

        static int S(int3 p) => p.x + P * (p.y + P * p.z);
        static int Cell(int3 p) => p.x + C * (p.y + C * p.z);

        public void Execute()
        {
            vertices.Clear();
            indices.Clear();
            int3 first = voxels.ChunkCoord(chunk) * VoxelAccess.Size - 2;

            var fill = new NativeArray<byte>(P * P * P, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var mat = new NativeArray<byte>(P * P * P, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            int filled = 0;
            for (int z = 0; z < P; z++)
            for (int y = 0; y < P; y++)
            for (int x = 0; x < P; x++)
            {
                var p = new int3(x, y, z);
                voxels.ReadForMesh(first + p, out byte f, out byte m);
                fill[S(p)] = f;
                mat[S(p)] = m;
                if (f >= 128) filled++;
            }
            if (filled == 0 || filled == P * P * P) return;

            var cellVertex = new NativeArray<int>(C * C * C, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var corner = new NativeArray<float>(8, Allocator.Temp);

            for (int z = 1; z < C - 1; z++)
            for (int y = 1; y < C - 1; y++)
            for (int x = 1; x < C - 1; x++)
            {
                var cell = new int3(x, y, z);
                int inside = 0, solid = 0, rock = 0;
                for (int i = 0; i < 8; i++)
                {
                    int s = S(cell + new int3(i & 1, (i >> 1) & 1, (i >> 2) & 1));
                    corner[i] = fill[s];
                    if (fill[s] >= 128) { inside |= 1 << i; solid++; if (mat[s] == VoxelMaterial.Rock) rock++; }
                }
                if (inside == 0 || inside == 255) continue;

                float3 sum = 0;
                int crossings = 0;
                for (int axis = 0; axis < 3; axis++)
                for (int i = 0; i < 8; i++)
                {
                    int bit = 1 << axis;
                    if ((i & bit) != 0) continue;
                    int j = i | bit;
                    if (((inside >> i) & 1) == ((inside >> j) & 1)) continue;
                    float t = (127.5f - corner[i]) / (corner[j] - corner[i]);
                    var at = new float3(i & 1, (i >> 1) & 1, (i >> 2) & 1);
                    at[axis] = t;
                    sum += at;
                    crossings++;
                }

                // Geniş pencereli eğim, voxel basamaklarını gölgede gizler.
                float3 gradient = 0;
                for (int k = -1; k <= 2; k++)
                for (int j = -1; j <= 2; j++)
                for (int i = -1; i <= 2; i++)
                {
                    float value = fill[S(cell + new int3(i, j, k))];
                    var side = new float3(i > 0 ? 1 : -1, j > 0 ? 1 : -1, k > 0 ? 1 : -1);
                    var weight = new float3(i == 0 || i == 1 ? 3 : 1, j == 0 || j == 1 ? 3 : 1, k == 0 || k == 1 ? 3 : 1);
                    gradient += value * side * weight.yzx * weight.zxy;
                }

                cellVertex[Cell(cell)] = vertices.Length;
                vertices.Add(new TerrainVertex
                {
                    position = voxels.origin + ((float3)(first + cell) + 0.5f + sum / crossings) * voxels.voxel,
                    normal = -math.normalizesafe(gradient, new float3(0, -1, 0)),
                    color = new Color32((byte)(rock * 255 / solid), 0, 0, 255),
                });
            }

            // Her chunk kendi örneklerinden çıkan kenarların yüzlerini üretir.
            for (int z = 2; z < P - 2; z++)
            for (int y = 2; y < P - 2; y++)
            for (int x = 2; x < P - 2; x++)
            {
                var s = new int3(x, y, z);
                bool a = fill[S(s)] >= 128;
                for (int axis = 0; axis < 3; axis++)
                {
                    var next = s;
                    next[axis]++;
                    if (a == fill[S(next)] >= 128) continue;
                    int3 u = 0, v = 0;
                    u[(axis + 1) % 3] = 1;
                    v[(axis + 2) % 3] = 1;
                    int c0 = cellVertex[Cell(s - u - v)], c1 = cellVertex[Cell(s - v)];
                    int c2 = cellVertex[Cell(s)], c3 = cellVertex[Cell(s - u)];
                    if (a) { Triangle(c0, c1, c2); Triangle(c0, c2, c3); }
                    else { Triangle(c0, c2, c1); Triangle(c0, c3, c2); }
                }
            }
        }

        void Triangle(int a, int b, int c)
        {
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
        }
    }
}
