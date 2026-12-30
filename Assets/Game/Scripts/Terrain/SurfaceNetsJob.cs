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
        const float SkirtDepth = 3f;          // voxel
        const int MaxGap = 6;                 // görüntüde kapatılan en uzun boşluk (voxel)
        const float KeepOpen = 3f;            // m

        public VoxelAccess voxels;
        public int chunk;
        /// <summary>Kameranın yakınında boşluk doldurulmaz: içinde durulan alçak oyuk kapanmasın.</summary>
        public float3 eye;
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
            Smooth(first, fill, mat);
            CloseGaps(first, fill, mat);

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
                    if (fill[s] >= 128) { inside |= 1 << i; solid++; if (mat[s] == VoxelMaterial.Rock || mat[s] == VoxelMaterial.Rubble) rock++; }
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
                    int3 p0 = s - u - v, p1 = s - v, p3 = s - u;
                    Skirt(fill, first, c0, c1, p0, p1);
                    Skirt(fill, first, c1, c2, p1, s);
                    Skirt(fill, first, c2, c3, s, p3);
                    Skirt(fill, first, c3, c0, p3, p0);
                }
            }
        }

        /// <summary>
        /// Kayan kum hücre hücre taşındığı için ham yüzey diken diken görünür. Görüntüde doluluk
        /// komşularıyla (her eksende 1-2-1) yumuşatılır; voxeller değişmez, kaya keskin kalır.
        /// Komşu chunk'lar aynı sonucu bulsun diye pencere dışı dünyadan okunur.
        /// </summary>
        void Smooth(int3 first, NativeArray<byte> fill, NativeArray<byte> mat)
        {
            const int W = P + 2;
            var a = new NativeArray<int>(W * W * W, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var b = new NativeArray<int>(W * W * W, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (int z = 0; z < W; z++)
            for (int y = 0; y < W; y++)
            for (int x = 0; x < W; x++)
            {
                var p = new int3(x, y, z) - 1;
                byte f;
                if (math.all(p >= 0) && math.all(p < P)) f = fill[S(p)];
                else voxels.ReadForMesh(first + p, out f, out _);
                a[x + W * (y + W * z)] = f;
            }

            // Eksen eksen: her geçiş bir sonrakinin ihtiyaç duyduğu kenar payını da hesaplar.
            for (int axis = 0; axis < 3; axis++)
            {
                int step = axis == 0 ? 1 : axis == 1 ? W : W * W;
                int3 low = new int3(1, axis < 1 ? 0 : 1, axis < 2 ? 0 : 1);
                for (int z = low.z; z < W - low.z; z++)
                for (int y = low.y; y < W - low.y; y++)
                for (int x = low.x; x < W - low.x; x++)
                {
                    int i = x + W * (y + W * z);
                    b[i] = a[i - step] + 2 * a[i] + a[i + step];
                }
                (a, b) = (b, a);
            }

            for (int z = 0; z < P; z++)
            for (int y = 0; y < P; y++)
            for (int x = 0; x < P; x++)
            {
                int s = S(new int3(x, y, z));
                if (fill[s] > 0 && mat[s] != VoxelMaterial.Sand) continue;
                fill[s] = (byte)((a[x + 1 + W * (y + 1 + W * (z + 1))] + 32) / 64);
            }
        }

        /// <summary>
        /// Çöken kum tabaka tabaka düşer; aradaki boşluklardan gökyüzü görünür. Kumdan tavan kalıcı
        /// olamayacağı için altındaki kısa boşluk yalnızca görüntüde doldurulur; voxeller değişmez, kaya
        /// tavanlara dokunulmaz. Komşu chunk'lar aynı sonucu bulsun diye pencere dışı dünyadan okunur.
        /// </summary>
        void CloseGaps(int3 first, NativeArray<byte> fill, NativeArray<byte> mat)
        {
            for (int z = 0; z < P; z++)
            for (int x = 0; x < P; x++)
            {
                int gap = 0;
                bool floor = false;
                for (int y = -MaxGap; y < P + MaxGap; y++)
                {
                    byte f, m;
                    if (y >= 0 && y < P)
                    {
                        int s = S(new int3(x, y, z));
                        f = fill[s];
                        m = mat[s];
                    }
                    else voxels.ReadForMesh(first + new int3(x, y, z), out f, out m);

                    if (f < 128) { gap++; continue; }
                    if (floor && gap > 0 && gap <= MaxGap && m == VoxelMaterial.Sand)
                        for (int k = math.max(y - gap, 0); k < math.min(y, P); k++)
                        {
                            var centre = voxels.origin + ((float3)(first + new int3(x, k, z)) + 0.5f) * voxels.voxel;
                            // Kaya objesinin yeri doldurulmaz: collider içinden geçmesin.
                            if (mat[S(new int3(x, k, z))] != VoxelMaterial.Boulder && math.distancesq(centre, eye) > KeepOpen * KeepOpen) fill[S(new int3(x, k, z))] = 192;
                        }
                    floor = true;
                    gap = 0;
                }
            }
        }

        /// <summary>
        /// Komşu chunk'lar farklı anlarda yenilendiğinde aralarında açılan yarığı, sınır kenarından
        /// zeminin içine inen bir etek örter.
        /// </summary>
        void Skirt(NativeArray<byte> fill, int3 first, int a, int b, int3 cellA, int3 cellB)
        {
            bool3 low = (cellA == 1) & (cellB == 1), high = (cellA == C - 2) & (cellB == C - 2);
            if (!math.any(low | high)) return;
            float depth = SkirtDepth * voxels.voxel;
            var top0 = vertices[a];
            var top1 = vertices[b];
            var end0 = top0;
            var end1 = top1;
            end0.position -= end0.normal * depth;
            end1.position -= end1.normal * depth;
            // İnce duvarda etek öbür yandaki boşluğa sarkmasın.
            if (!Solid(fill, first, end0.position) || !Solid(fill, first, end1.position)) return;
            top0.color.g = top1.color.g = end0.color.g = end1.color.g = 255;
            int at = vertices.Length;
            vertices.Add(top0);
            vertices.Add(top1);
            vertices.Add(end1);
            vertices.Add(end0);
            Triangle(at, at + 1, at + 2);
            Triangle(at, at + 2, at + 3);
        }

        bool Solid(NativeArray<byte> fill, int3 first, float3 position)
        {
            int3 p = (int3)math.round((position - voxels.origin) / voxels.voxel - 0.5f) - first;
            return fill[S(math.clamp(p, 0, P - 1))] >= 128;
        }

        void Triangle(int a, int b, int c)
        {
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
        }
    }
}
