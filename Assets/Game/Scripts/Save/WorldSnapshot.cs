using System;
using System.IO;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace BDY
{
    /// <summary>
    /// Kaydedilecek arazinin bir andaki sıkışık hâli. Dünyadan bağımsızdır: oyun sürerken arka planda
    /// dosyaya açılarak yazılır, dosyanın biçimi sıkışık değildir.
    /// </summary>
    public sealed class WorldSnapshot
    {
        public long removedUnits;
        public int[] chunks;
        public byte[][] packed;   // chunk'ın önce doluluğu, sonra malzemesi: (adet, değer) çiftleri

        /// <summary>Dosyada kaplayacağı yer.</summary>
        public long Bytes => 12 + chunks.Length * (4L + VoxelAccess.Volume * 2);

        public void Write(BinaryWriter writer)
        {
            writer.Write(removedUnits);
            writer.Write(chunks.Length);
            var voxels = new byte[VoxelAccess.Volume * 2];
            for (int n = 0; n < chunks.Length; n++)
            {
                writer.Write(chunks[n]);
                int at = 0;
                var runs = packed[n];
                for (int i = 0; i < runs.Length; i += 2)
                {
                    voxels.AsSpan(at, runs[i] + 1).Fill(runs[i + 1]);
                    at += runs[i] + 1;
                }
                if (at != voxels.Length) throw new InvalidDataException("Arazi kaydı eksik");
                writer.Write(voxels);
            }
        }
    }

    /// <summary>Chunk'ları tekrar uzunluğuyla sıkıştırır; her birine en kötü duruma yetecek yer ayrılır.</summary>
    [BurstCompile]
    unsafe struct PackChunksJob : IJobParallelFor
    {
        public const int MaxBytes = VoxelAccess.Volume * 2 * 2;

        [ReadOnly] public NativeArray<ChunkHeader> chunks;
        [ReadOnly] public NativeArray<int> list;
        [NativeDisableParallelForRestriction] public NativeArray<byte> output;
        public NativeArray<int> lengths;

        public void Execute(int n)
        {
            var h = chunks[list[n]];
            byte* to = (byte*)output.GetUnsafePtr() + (long)n * MaxBytes;
            int length = Pack(h.fill, to);
            lengths[n] = length + Pack(h.mat, to + length);
        }

        internal static int Pack([NoAlias] byte* from, [NoAlias] byte* to)
        {
            int length = 0;
            for (int i = 0; i < VoxelAccess.Volume;)
            {
                byte value = from[i];
                int end = i + 1, stop = Unity.Mathematics.math.min(i + 256, VoxelAccess.Volume);
                while (end < stop && from[end] == value) end++;
                to[length++] = (byte)(end - i - 1);
                to[length++] = value;
                i = end;
            }
            return length;
        }
    }
}
