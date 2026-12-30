using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace BDY
{
    /// <summary>
    /// Kayıt: tepe aynı sayılardan yeniden üretildiği için yalnızca kazıyla ya da kum akışıyla
    /// değişen chunk'lar yazılır.
    /// </summary>
    public unsafe partial class VoxelWorld
    {
        const int PackBatch = 128;   // aynı anda sıkıştırılan chunk; ayrılan belleği sınırlar

        // Kayda girecek chunk'lar ve son sıkışık hâlleri; hâli olmayan, son kayıttan beri değişmiştir.
        readonly HashSet<int> modified = new HashSet<int>();
        readonly Dictionary<int, byte[]> packed = new Dictionary<int, byte[]>();

        /// <summary>Chunk'ın voxelleri değişti: kayda girer.</summary>
        void Modify(int ci)
        {
            modified.Add(ci);
            unsent?.Add(ci);
            packed.Remove(ci);
        }

        /// <summary>Arazinin şu anki hâli. Yalnız son kayıttan beri değişen chunk'lar yeniden sıkıştırılır.</summary>
        public WorldSnapshot Snapshot()
        {
            CompleteSand();
            var all = new List<int>();
            var changed = new List<int>();
            foreach (int ci in modified)
            {
                if (chunks[ci].state != ChunkState.Stored) continue;
                all.Add(ci);
                if (!packed.ContainsKey(ci)) changed.Add(ci);
            }
            Pack(changed);

            var result = new WorldSnapshot { removedUnits = RemovedUnits, chunks = all.ToArray(), packed = new byte[all.Count][] };
            for (int n = 0; n < all.Count; n++) result.packed[n] = packed[all[n]];
            return result;
        }

        void Pack(List<int> changed)
        {
            if (changed.Count == 0) return;
            int most = math.min(changed.Count, PackBatch);
            var output = new NativeArray<byte>(most * PackChunksJob.MaxBytes, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var lengths = new NativeArray<int>(most, Allocator.TempJob);
            var list = new NativeArray<int>(most, Allocator.TempJob);
            for (int start = 0; start < changed.Count; start += most)
            {
                int count = math.min(most, changed.Count - start);
                for (int n = 0; n < count; n++) list[n] = changed[start + n];
                new PackChunksJob { chunks = chunks, list = list, output = output, lengths = lengths }.Schedule(count, 1).Complete();
                for (int n = 0; n < count; n++)
                    packed[list[n]] = output.GetSubArray(n * PackChunksJob.MaxBytes, lengths[n]).ToArray();
            }
            output.Dispose();
            lengths.Dispose();
            list.Dispose();
        }

        /// <summary>Yeni üretilmiş tepenin üstüne kaydedilmiş hâli yazar.</summary>
        public void Read(BinaryReader reader)
        {
            CompleteSand();
            RemovedUnits = reader.ReadInt64();
            int count = reader.ReadInt32();
            for (int n = 0; n < count; n++)
            {
                int ci = reader.ReadInt32();
                var fill = reader.ReadBytes(VoxelAccess.Volume);
                var mat = reader.ReadBytes(VoxelAccess.Volume);
                if (mat.Length != VoxelAccess.Volume) throw new EndOfStreamException("Kayıt yarım");
                Materialize(ci);
                Flush();
                var h = chunks[ci];
                fixed (byte* from = fill) UnsafeUtility.MemCpy(h.fill, from, VoxelAccess.Volume);
                fixed (byte* from = mat) UnsafeUtility.MemCpy(h.mat, from, VoxelAccess.Volume);
                // Kaya objelerinin işareti onlar yüklenince yeniden konur.
                for (int i = 0; i < VoxelAccess.Volume; i++)
                    if (h.mat[i] == VoxelMaterial.Boulder) h.mat[i] = VoxelMaterial.Sand;
                Modify(ci);
                dirty.Add(ci);
                // Kayarken kaydedildiyse kum kaldığı yerden akar; durgunsa hemen geri uyur.
                Wake(ci);
                int3 first = access.ChunkCoord(ci) * VoxelAccess.Size;
                CheckRocks(first, first + VoxelAccess.Size - 1);
            }
        }
    }
}
