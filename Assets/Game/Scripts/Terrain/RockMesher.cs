using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace BDY
{
    /// <summary>Kopan kayanın yüzeyi, arazininkiyle aynı yöntemle (surface nets) çıkarılır.</summary>
    public static unsafe class RockMesher
    {
        /// <summary>Köşeler pivot'a göredir (metre).</summary>
        public static Mesh Build(RockGrid grid, float voxel, float3 pivot)
        {
            const int Size = VoxelAccess.Size;
            int3 dims = (grid.size + Size - 1) / Size;
            dims.y += 1;   // altta boş bir kat: mesh işi y < 0'ı zemin sayar
            var chunks = new NativeArray<ChunkHeader>(dims.x * dims.y * dims.z, Allocator.TempJob);
            var access = new VoxelAccess
            {
                chunks = chunks, dims = dims, voxel = voxel, origin = -pivot - new float3(0, Size * voxel, 0),
            };

            var from = (byte*)grid.fill.GetUnsafeReadOnlyPtr();
            for (int ci = 0; ci < chunks.Length; ci++)
            {
                int3 first = access.ChunkCoord(ci) * Size - new int3(0, Size, 0);
                if (first.y < 0) continue;
                var h = new ChunkHeader
                {
                    state = ChunkState.Stored,
                    fill = (byte*)UnsafeUtility.Malloc(VoxelAccess.Volume, 16, Allocator.TempJob),
                    mat = (byte*)UnsafeUtility.Malloc(VoxelAccess.Volume, 16, Allocator.TempJob),
                };
                UnsafeUtility.MemClear(h.fill, VoxelAccess.Volume);
                UnsafeUtility.MemSet(h.mat, VoxelMaterial.Rock, VoxelAccess.Volume);
                int3 to = math.min(grid.size - first, Size);
                for (int y = 0; y < to.y; y++)
                for (int z = 0; z < to.z; z++)
                    UnsafeUtility.MemCpy(h.fill + VoxelAccess.Local(0, y, z), from + grid.Index(first + new int3(0, y, z)), to.x);
                chunks[ci] = h;
            }

            var vertices = new NativeList<TerrainVertex>(Allocator.TempJob);
            var indices = new NativeList<int>(Allocator.TempJob);
            var allVertices = new NativeList<TerrainVertex>(Allocator.TempJob);
            var allIndices = new NativeList<int>(Allocator.TempJob);
            for (int ci = 0; ci < chunks.Length; ci++)
            {
                if (chunks[ci].state != ChunkState.Stored) continue;
                new SurfaceNetsJob { voxels = access, chunk = ci, vertices = vertices, indices = indices, eye = 1e9f }.Run();
                int offset = allVertices.Length;
                allVertices.AddRange(vertices.AsArray());
                for (int i = 0; i < indices.Length; i++) allIndices.Add(indices[i] + offset);
            }

            var mesh = new Mesh { name = "Kaya" };
            mesh.SetVertexBufferParams(allVertices.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4));
            mesh.SetVertexBufferData(allVertices.AsArray(), 0, 0, allVertices.Length);
            mesh.SetIndexBufferParams(allIndices.Length, IndexFormat.UInt32);
            mesh.SetIndexBufferData(allIndices.AsArray(), 0, 0, allIndices.Length);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, allIndices.Length));
            mesh.RecalculateBounds();

            foreach (var h in chunks)
            {
                if (h.state != ChunkState.Stored) continue;
                UnsafeUtility.Free(h.fill, Allocator.TempJob);
                UnsafeUtility.Free(h.mat, Allocator.TempJob);
            }
            chunks.Dispose();
            vertices.Dispose();
            indices.Dispose();
            allVertices.Dispose();
            allIndices.Dispose();
            return mesh;
        }
    }
}
