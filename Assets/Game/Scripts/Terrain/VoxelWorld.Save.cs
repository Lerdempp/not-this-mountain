using System.Collections.Generic;
using System.IO;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace BDY
{
    /// <summary>
    /// Kayıt: tepe aynı sayılardan yeniden üretildiği için yalnızca kazıyla ya da kum akışıyla
    /// değişen chunk'lar yazılır.
    /// </summary>
    public unsafe partial class VoxelWorld
    {
        readonly HashSet<int> modified = new HashSet<int>();

        /// <summary>Arazinin kayıtta kaplayacağı yaklaşık yer.</summary>
        public int SaveBytes => modified.Count * (VoxelAccess.Volume * 2 + 4) + 16;

        public void Write(BinaryWriter writer)
        {
            CompleteSand();
            writer.Write(RemovedUnits);
            var list = new List<int>();
            foreach (int ci in modified)
                if (chunks[ci].state == ChunkState.Stored) list.Add(ci);
            writer.Write(list.Count);
            var buffer = new byte[VoxelAccess.Volume];
            foreach (int ci in list)
            {
                writer.Write(ci);
                var h = chunks[ci];
                fixed (byte* to = buffer) UnsafeUtility.MemCpy(to, h.fill, VoxelAccess.Volume);
                writer.Write(buffer);
                fixed (byte* to = buffer) UnsafeUtility.MemCpy(to, h.mat, VoxelAccess.Volume);
                writer.Write(buffer);
            }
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
                modified.Add(ci);
                dirty.Add(ci);
                // Kayarken kaydedildiyse kum kaldığı yerden akar; durgunsa hemen geri uyur.
                Wake(ci);
                int3 first = access.ChunkCoord(ci) * VoxelAccess.Size;
                CheckRocks(first, first + VoxelAccess.Size - 1);
            }
        }
    }
}
