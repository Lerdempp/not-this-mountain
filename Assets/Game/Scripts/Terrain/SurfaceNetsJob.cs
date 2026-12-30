using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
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
    public unsafe struct SurfaceNetsJob : IJob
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

        const int W = P + 2;                          // yumuşatma için her yanda bir örnek daha

        public void Execute()
        {
            vertices.Clear();
            indices.Clear();
            int3 first = voxels.ChunkCoord(chunk) * VoxelAccess.Size - 2;

            var fill = new NativeArray<byte>(P * P * P, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var mat = new NativeArray<byte>(P * P * P, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var wide = new NativeArray<byte>(W * W * W, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var wideMat = new NativeArray<byte>(W, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            byte* f = (byte*)fill.GetUnsafePtr(), m = (byte*)mat.GetUnsafePtr();
            byte* w = (byte*)wide.GetUnsafePtr(), wm = (byte*)wideMat.GetUnsafePtr();
            int filled = 0;
            for (int z = 0; z < W; z++)
            for (int y = 0; y < W; y++)
            {
                byte* row = w + W * (y + W * z);
                ReadRow(first + new int3(-1, y - 1, z - 1), W, row, wm);
                if (y == 0 || y > P || z == 0 || z > P) continue;
                int s = S(new int3(0, y - 1, z - 1));
                UnsafeUtility.MemCpy(f + s, row + 1, P);
                UnsafeUtility.MemCpy(m + s, wm + 1, P);
                for (int x = 0; x < P; x++) filled += f[s + x] >> 7;
            }
            if (filled == 0 || filled == P * P * P) return;
            Smooth(w, f, m);
            CloseGaps(first, fill, mat);

            // Her satırın dolu örnekleri bit olarak: yüzey geçmeyen hücreler toptan atlanır.
            var solidRows = new NativeArray<ulong>(P * P, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (int r = 0; r < P * P; r++) solidRows[r] = SolidBits(f + r * P);

            var cellVertex = new NativeArray<int>(C * C * C, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var corner = stackalloc float[8];
            const ulong Cells = ((1UL << (C - 2)) - 1) << 1;           // x: 1 .. C-2
            const ulong Samples = ((1UL << (P - 4)) - 1) << 2;         // x: 2 .. P-3

            for (int z = 1; z < C - 1; z++)
            for (int y = 1; y < C - 1; y++)
            {
                ulong r0 = solidRows[y + P * z], r1 = solidRows[y + 1 + P * z];
                ulong r2 = solidRows[y + P * (z + 1)], r3 = solidRows[y + 1 + P * (z + 1)];
                ulong any = r0 | r1 | r2 | r3, all = r0 & r1 & r2 & r3;
                for (ulong left = (any | any >> 1) & ~(all & all >> 1) & Cells; left != 0; left &= left - 1)
                {
                    var cell = new int3(math.tzcnt(left), y, z);
                    int inside = 0, solid = 0, rock = 0;
                    for (int i = 0; i < 8; i++)
                    {
                        int s = S(cell + new int3(i & 1, (i >> 1) & 1, (i >> 2) & 1));
                        corner[i] = f[s];
                        if (f[s] >= 128) { inside |= 1 << i; solid++; if (m[s] == VoxelMaterial.Rock || m[s] == VoxelMaterial.Rubble) rock++; }
                    }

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

                    // Geniş pencereli eğim (4×4×4, ağırlıklar 1-3-3-1), voxel basamaklarını gölgede gizler.
                    int3 gradient = 0;
                    byte* from = f + S(cell - 1);
                    for (int k = 0; k < 4; k++)
                    for (int j = 0; j < 4; j++)
                    {
                        byte* v = from + P * (j + P * k);
                        int wy = j == 1 || j == 2 ? 3 : 1, wz = k == 1 || k == 2 ? 3 : 1;
                        int across = v[0] + v[3] + 3 * (v[1] + v[2]);
                        gradient.x += (v[2] + v[3] - v[0] - v[1]) * wy * wz;
                        gradient.y += (j > 1 ? across : -across) * wz;
                        gradient.z += (k > 1 ? across : -across) * wy;
                    }

                    cellVertex[Cell(cell)] = vertices.Length;
                    vertices.Add(new TerrainVertex
                    {
                        position = voxels.origin + ((float3)(first + cell) + 0.5f + sum / crossings) * voxels.voxel,
                        normal = -math.normalizesafe((float3)gradient, new float3(0, -1, 0)),
                        color = new Color32((byte)(rock * 255 / solid), 0, 0, 255),
                    });
                }
            }

            // Her chunk kendi örneklerinden çıkan kenarların yüzlerini üretir.
            for (int z = 2; z < P - 2; z++)
            for (int y = 2; y < P - 2; y++)
            {
                ulong row = solidRows[y + P * z];
                ulong alongX = row ^ row >> 1, alongY = row ^ solidRows[y + 1 + P * z], alongZ = row ^ solidRows[y + P * (z + 1)];
                for (ulong left = (alongX | alongY | alongZ) & Samples; left != 0; left &= left - 1)
                {
                    int x = math.tzcnt(left);
                    var s = new int3(x, y, z);
                    bool a = (row >> x & 1) != 0;
                    for (int axis = 0; axis < 3; axis++)
                    {
                        if (((axis == 0 ? alongX : axis == 1 ? alongY : alongZ) >> x & 1) == 0) continue;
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
        }

        static ulong SolidBits(byte* row)
        {
            ulong bits = 0;
            for (int x = 0; x < P; x++) bits |= (ulong)(row[x] >> 7) << x;
            return bits;
        }

        /// <summary>x yönünde count örneği okur; sonuç ReadForMesh ile aynıdır, chunk'ta bir kez aranır.</summary>
        void ReadRow(int3 from, int count, byte* fill, byte* mat)
        {
            UnsafeUtility.MemClear(mat, count);   // VoxelMaterial.Sand
            int3 size = voxels.VoxelDims;
            if (from.y < 0) { UnsafeUtility.MemSet(fill, 255, count); return; }
            UnsafeUtility.MemClear(fill, count);
            if (from.y >= size.y || from.z < 0 || from.z >= size.z) return;
            int end = math.min(from.x + count, size.x);
            for (int x = math.max(from.x, 0); x < end;)
            {
                int stop = math.min((x | (VoxelAccess.Size - 1)) + 1, end), to = x - from.x;
                var h = voxels.chunks[voxels.ChunkIndex(new int3(x, from.y, from.z) >> 5)];
                if (h.state == ChunkState.Stored)
                {
                    int at = VoxelAccess.Local(x & 31, from.y & 31, from.z & 31);
                    UnsafeUtility.MemCpy(fill + to, h.fill + at, stop - x);
                    UnsafeUtility.MemCpy(mat + to, h.mat + at, stop - x);
                }
                else if (h.state == ChunkState.Solid) UnsafeUtility.MemSet(fill + to, 255, stop - x);
                x = stop;
            }
        }

        /// <summary>
        /// Kayan kum hücre hücre taşındığı için ham yüzey diken diken görünür. Görüntüde doluluk
        /// komşularıyla (her eksende 1-2-1) yumuşatılır; voxeller değişmez, kaya keskin kalır.
        /// Komşu chunk'lar aynı sonucu bulsun diye pencere dışı dünyadan okunur (wide bir örnek geniştir).
        /// </summary>
        static void Smooth(byte* wide, byte* fill, byte* mat)
        {
            var first = new NativeArray<ushort>(W * W * W, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var second = new NativeArray<ushort>(W * W * W, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            ushort* a = (ushort*)first.GetUnsafePtr(), b = (ushort*)second.GetUnsafePtr();
            for (int i = 0; i < W * W * W; i++) a[i] = wide[i];

            // Eksen eksen: her geçiş bir sonrakinin ihtiyaç duyduğu kenar payını da hesaplar.
            for (int axis = 0; axis < 3; axis++)
            {
                int step = axis == 0 ? 1 : axis == 1 ? W : W * W;
                int lowY = axis < 1 ? 0 : 1, lowZ = axis < 2 ? 0 : 1;
                for (int z = lowZ; z < W - lowZ; z++)
                for (int y = lowY; y < W - lowY; y++)
                {
                    int row = 1 + W * (y + W * z);
                    Blend(a + row - step, a + row, a + row + step, b + row, W - 2);
                }
                var swap = a;
                a = b;
                b = swap;
            }

            for (int z = 0; z < P; z++)
            for (int y = 0; y < P; y++)
            {
                int s = P * (y + P * z);
                Settle(a + 1 + W * (y + 1 + W * (z + 1)), fill + s, mat + s);
            }
        }

        static void Blend([NoAlias] ushort* before, [NoAlias] ushort* here, [NoAlias] ushort* after, [NoAlias] ushort* to, int count)
        {
            for (int x = 0; x < count; x++) to[x] = (ushort)(before[x] + 2 * here[x] + after[x]);
        }

        static void Settle([NoAlias] ushort* smooth, [NoAlias] byte* fill, [NoAlias] byte* mat)
        {
            for (int x = 0; x < P; x++)
            {
                bool keep = fill[x] > 0 & mat[x] != VoxelMaterial.Sand;
                fill[x] = keep ? fill[x] : (byte)((smooth[x] + 32) >> 6);
            }
        }

        /// <summary>
        /// Çöken kum tabaka tabaka düşer; aradaki boşluklardan gökyüzü görünür. Kumdan tavan kalıcı
        /// olamayacağı için altındaki kısa boşluk yalnızca görüntüde doldurulur; voxeller değişmez, kaya
        /// tavanlara dokunulmaz. Komşu chunk'lar aynı sonucu bulsun diye pencere dışı dünyadan okunur.
        /// </summary>
        void CloseGaps(int3 first, NativeArray<byte> fill, NativeArray<byte> mat)
        {
            var row = stackalloc byte[P];
            var rowMat = stackalloc byte[P];
            byte* f = (byte*)fill.GetUnsafePtr();
            for (int z = 0; z < P; z++)
            {
                // Altında zemin olan boşluğun üstü kapanan sütunlar; çoğu dilimde hiç yoktur.
                ulong floor = 0, previous = 0, roofed = 0;
                for (int y = -MaxGap; y < P + MaxGap; y++)
                {
                    ulong solid;
                    if (y >= 0 && y < P) solid = SolidBits(f + P * (y + P * z));
                    else
                    {
                        ReadRow(first + new int3(0, y, z), P, row, rowMat);
                        solid = SolidBits(row);
                    }
                    roofed |= solid & ~previous & floor;
                    floor |= solid;
                    previous = solid;
                }
                for (; roofed != 0; roofed &= roofed - 1) CloseColumn(first, math.tzcnt(roofed), z, fill, mat);
            }
        }

        void CloseColumn(int3 first, int x, int z, NativeArray<byte> fill, NativeArray<byte> mat)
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
