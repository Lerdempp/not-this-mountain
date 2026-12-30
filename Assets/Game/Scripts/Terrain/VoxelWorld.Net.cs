using System;
using System.Collections.Generic;
using System.IO;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace BDY
{
    /// <summary>
    /// Arazinin ağdan gönderilen hâli. Ev sahibi chunk'ların son gönderdiği kopyasını tutar ve yalnız
    /// farkı yollar; misafir farkı kendi arazisine işler, kumu kendisi hesaplamaz.
    /// </summary>
    public unsafe partial class VoxelWorld
    {
        const int ChangeBatch = 64;

        HashSet<int> unsent;                                  // null: izlenmiyor
        readonly HashSet<int> urgent = new HashSet<int>();    // kazılan yer: akan kumu beklemeden gider
        readonly Dictionary<int, IntPtr> sent = new Dictionary<int, IntPtr>();

        public bool HasUnsent => unsent != null && unsent.Count > 0;
        public bool HasUrgent => unsent != null && urgent.Count > 0;

        /// <summary>Odada misafir varken değişen chunk'lar izlenir.</summary>
        public void TrackChanges(bool on)
        {
            if (on)
            {
                unsent ??= new HashSet<int>();
                return;
            }
            unsent = null;
            urgent.Clear();
            foreach (var copy in sent.Values) UnsafeUtility.Free((void*)copy, Allocator.Persistent);
            sent.Clear();
        }

        /// <summary>
        /// Son gönderimden beri değişenler; gönderilmiş sayılır. dugOnly ise yalnız kazılan yerler.
        /// Kum adımı sürerken çağrılmaz.
        /// </summary>
        public byte[] PackUnsent(bool dugOnly)
        {
            CompleteSand();
            Flush();
            var items = new List<(int ci, bool full)>();
            foreach (int ci in dugOnly ? urgent : unsent)
            {
                if (chunks[ci].state != ChunkState.Stored) continue;
                bool full = !sent.ContainsKey(ci);
                if (full) sent[ci] = (IntPtr)UnsafeUtility.Malloc(VoxelAccess.Volume * 2, 16, Allocator.Persistent);
                items.Add((ci, full));
            }
            if (dugOnly) unsent.ExceptWith(urgent);
            else unsent.Clear();
            urgent.Clear();

            var data = new MemoryStream();
            using var writer = new BinaryWriter(data);
            writer.Write(RemovedUnits);
            if (items.Count == 0) return data.ToArray();

            int most = math.min(items.Count, ChangeBatch);
            var output = new NativeArray<byte>(most * PackChunksJob.MaxBytes, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var lengths = new NativeArray<int>(most, Allocator.TempJob);
            var list = new NativeArray<int2>(most, Allocator.TempJob);
            var copies = new NativeArray<IntPtr>(most, Allocator.TempJob);
            for (int start = 0; start < items.Count; start += most)
            {
                int count = math.min(most, items.Count - start);
                for (int n = 0; n < count; n++)
                {
                    var (ci, full) = items[start + n];
                    list[n] = new int2(ci, full ? 1 : 0);
                    copies[n] = sent[ci];
                }
                new PackDifferenceJob { chunks = chunks, list = list, copies = copies, output = output, lengths = lengths }.Schedule(count, 1).Complete();
                for (int n = 0; n < count; n++)
                    if (lengths[n] > 0)
                        WriteChunk(writer, list[n].x, list[n].y != 0, output.AsReadOnlySpan().Slice(n * PackChunksJob.MaxBytes, lengths[n]));
            }
            output.Dispose();
            lengths.Dispose();
            list.Dispose();
            copies.Dispose();
            return data.ToArray();
        }

        static void WriteChunk(BinaryWriter writer, int ci, bool full, ReadOnlySpan<byte> runs)
        {
            writer.Write(ci);
            writer.Write(full);
            writer.Write(runs.Length);
            writer.Write(runs);
        }

        /// <summary>Kaydın sıkışık hâlini PackUnsent ile aynı biçimde yazar: odaya yeni giren bunu alır.</summary>
        public static void WriteAll(BinaryWriter writer, WorldSnapshot snapshot)
        {
            writer.Write(snapshot.removedUnits);
            for (int n = 0; n < snapshot.chunks.Length; n++) WriteChunk(writer, snapshot.chunks[n], true, snapshot.packed[n]);
        }

        /// <summary>
        /// Ev sahibinden gelen değişiklikleri işler. Mesh işleri sürmüyorken çağrılır. start, verinin
        /// data içindeki yeridir.
        /// </summary>
        public void ApplyChanges(byte[] data, int start, bool rebuild)
        {
            CompleteSand();
            using var reader = new BinaryReader(new MemoryStream(data, start, data.Length - start));
            RemovedUnits = reader.ReadInt64();
            var items = new NativeList<int4>(Allocator.TempJob);
            while (reader.BaseStream.Position < reader.BaseStream.Length)
            {
                int ci = reader.ReadInt32();
                bool full = reader.ReadBoolean();
                int length = reader.ReadInt32();
                int at = start + (int)reader.BaseStream.Position;
                if (ci < 0 || ci >= chunks.Length || length < 0 || length > data.Length - at)
                {
                    items.Dispose();
                    throw new InvalidDataException("Arazi verisi bozuk");
                }
                Materialize(ci);
                modified.Add(ci);
                items.Add(new int4(ci, full ? 1 : 0, at, length));
                reader.BaseStream.Position += length;
            }
            Flush();

            var bytes = new NativeArray<byte>(data, Allocator.TempJob);
            var boxes = new NativeArray<int3x2>(items.Length, Allocator.TempJob);
            new ApplyDifferenceJob { chunks = chunks, list = items.AsArray(), data = bytes, boxes = boxes }.Schedule(items.Length, 1).Complete();
            for (int n = 0; n < items.Length; n++)
            {
                if (boxes[n].c0.x > boxes[n].c1.x) continue;
                int3 first = access.ChunkCoord(items[n].x) * VoxelAccess.Size;
                RemeshBox(first + boxes[n].c0, first + boxes[n].c1, rebuild ? dirty : flowDirty);
            }
            bytes.Dispose();
            boxes.Dispose();
            items.Dispose();
        }

        /// <summary>Bütün voxellerin özeti: iki makinedeki arazinin aynı olduğunu denetlemek için.</summary>
        public ulong Checksum()
        {
            CompleteSand();
            Flush();
            ulong sum = 14695981039346656037UL;
            for (int ci = 0; ci < chunks.Length; ci++)
            {
                // Kazılmamış dolu chunk bir makinede açılmış, diğerinde açılmamış olabilir; ikisi de aynı kumdur.
                if (chunks[ci].state != ChunkState.Stored || !modified.Contains(ci)) continue;
                sum = (sum ^ (ulong)ci) * 1099511628211UL;
                sum ^= math.hash(chunks[ci].fill, VoxelAccess.Volume) * 1099511628211UL;
                sum = (sum ^ math.hash(chunks[ci].mat, VoxelAccess.Volume)) * 1099511628211UL;
            }
            return sum;
        }
    }

    /// <summary>Chunk ile son gönderilen kopyası arasındaki farkı sıkıştırır ve kopyayı yeniler.</summary>
    [BurstCompile]
    unsafe struct PackDifferenceJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<ChunkHeader> chunks;
        [ReadOnly] public NativeArray<int2> list;   // chunk, tamamı mı
        [ReadOnly] public NativeArray<IntPtr> copies;
        [NativeDisableParallelForRestriction] public NativeArray<byte> output;
        public NativeArray<int> lengths;

        public void Execute(int n)
        {
            var h = chunks[list[n].x];
            byte* copy = (byte*)copies[n];
            bool full = list[n].y != 0;
            byte* difference = stackalloc byte[VoxelAccess.Volume * 2];
            int changed = Compare(h.fill, copy, difference, full) | Compare(h.mat, copy + VoxelAccess.Volume, difference + VoxelAccess.Volume, full);
            if (!full && changed == 0)
            {
                lengths[n] = 0;
                return;
            }
            byte* to = (byte*)output.GetUnsafePtr() + (long)n * PackChunksJob.MaxBytes;
            int length = PackChunksJob.Pack(difference, to);
            lengths[n] = length + PackChunksJob.Pack(difference + VoxelAccess.Volume, to + length);
        }

        static int Compare([NoAlias] byte* now, [NoAlias] byte* copy, [NoAlias] byte* difference, bool full)
        {
            int changed = 0;
            for (int i = 0; i < VoxelAccess.Volume; i++)
            {
                byte d = (byte)(now[i] - (full ? 0 : copy[i]));
                difference[i] = d;
                changed |= d;
                copy[i] = now[i];
            }
            return changed;
        }
    }

    /// <summary>Farkı chunk'a işler ve gerçekten değişen kutuyu verir.</summary>
    [BurstCompile]
    unsafe struct ApplyDifferenceJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<ChunkHeader> chunks;
        [ReadOnly] public NativeArray<int4> list;   // chunk, tamamı mı, verideki yeri, uzunluğu
        [ReadOnly] public NativeArray<byte> data;
        [WriteOnly] public NativeArray<int3x2> boxes;

        public void Execute(int n)
        {
            var item = list[n];
            var h = chunks[item.x];
            bool full = item.y != 0;
            int3 min = VoxelAccess.Size, max = -1;
            int at = 0;
            for (int i = item.z; i + 1 < item.z + item.w; i += 2)
            {
                int end = math.min(at + data[i] + 1, VoxelAccess.Volume * 2);
                byte value = data[i + 1];
                if (!full && value == 0)
                {
                    at = end;
                    continue;
                }
                for (; at < end; at++)
                {
                    int local = at & (VoxelAccess.Volume - 1);
                    byte* cell = (at < VoxelAccess.Volume ? h.fill : h.mat) + local;
                    byte next = full ? value : (byte)(*cell + value);
                    if (*cell == next) continue;
                    *cell = next;
                    var p = new int3(local & 31, local >> 10, (local >> 5) & 31);
                    min = math.min(min, p);
                    max = math.max(max, p);
                }
            }
            boxes[n] = new int3x2(min, max);
        }
    }
}
