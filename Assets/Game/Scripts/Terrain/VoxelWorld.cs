using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace BDY
{
    /// <summary>Voxel verisi, kazma ve kum simülasyonu. Sahneden bağımsızdır.</summary>
    public unsafe partial class VoxelWorld : IDisposable
    {
        public const int MaxSandChunks = 400;
        public const int MaxRollReach = 12;
        /// <summary>Kayan kumun bir adımda alabileceği en uzun yol (hücre).</summary>
        public int RollReach = MaxRollReach;

        public VoxelAccess access;
        public readonly HillShape hill;
        /// <summary>Uyanık chunk'lar (sırada bekleyen ya da o an işlenen).</summary>
        public readonly HashSet<int> active = new HashSet<int>();
        /// <summary>Kazıyla değişen, mesh'i hemen yenilenecek chunk'lar.</summary>
        public readonly HashSet<int> dirty = new HashSet<int>();
        /// <summary>Kum akışıyla değişen chunk'lar; mesh'i daha seyrek yenilenir.</summary>
        public readonly HashSet<int> flowDirty = new HashSet<int>();
        /// <summary>Son kum adımında akışın olduğu yerler (xyz konum, w birim).</summary>
        public readonly List<float4> flow = new List<float4>();
        /// <summary>Bir kum adımında işlenecek en fazla chunk. Aşılırsa kum yavaşlar, kare süresi korunur.</summary>
        public int SandLimit = MaxSandChunks;

        NativeArray<ChunkHeader> chunks;
        /// <summary>Chunk başına uyanık 8³ bloklar.</summary>
        NativeArray<ulong> awake;
        /// <summary>Uyanık chunk'ların sırası: en uzun bekleyen önce işlenir.</summary>
        readonly Queue<int> waiting = new Queue<int>();
        readonly List<int> batch = new List<int>();
        readonly List<int> pending = new List<int>();
        readonly float repose;
        uint tick;

        // Arka planda süren kum adımı.
        bool sandRunning;
        NativeArray<int> sandList;
        NativeArray<ulong> sandBlocks, sandWakes;
        NativeArray<float4> sandFlow;

        public JobHandle SandHandle { get; private set; }
        public bool SandRunning => sandRunning;
        /// <summary>Uyanık chunk sayısı, arka planda işlenenler dahil.</summary>
        public int AwakeChunks => active.Count + (sandRunning ? sandList.Length : 0);
        public long InitialUnits { get; private set; }
        public long RemovedUnits { get; private set; }
        public int StoredChunks { get; private set; }
        public long VoxelBytes => (long)StoredChunks * VoxelAccess.Volume * 2;
        public double UnitVolume => access.voxel * (double)access.voxel * access.voxel / 255.0;
        public double RemovedVolume => RemovedUnits * UnitVolume;
        public double InitialVolume => InitialUnits * UnitVolume;
        public double RemovedPercent => InitialUnits == 0 ? 0 : RemovedUnits * 100.0 / InitialUnits;

        public VoxelWorld(float voxel, float hillHeight, float reposeDegrees)
        {
            hill = HillShape.Create(hillHeight);
            repose = math.tan(math.radians(reposeDegrees));

            float chunk = voxel * VoxelAccess.Size;
            float halfExtent = hill.radius + 3f;
            int across = (int)math.ceil(halfExtent * 2f / chunk);
            var dims = new int3(across, (int)math.ceil((hillHeight + 4f) / chunk), across);
            chunks = new NativeArray<ChunkHeader>(dims.x * dims.y * dims.z, Allocator.Persistent);
            awake = new NativeArray<ulong>(chunks.Length, Allocator.Persistent);
            access = new VoxelAccess
            {
                chunks = chunks,
                dims = dims,
                voxel = voxel,
                origin = new float3(-dims.x * chunk * 0.5f, 0f, -dims.z * chunk * 0.5f),
            };
            Generate();
        }

        void Generate()
        {
            var stored = new NativeList<int>(Allocator.TempJob);
            int solid = 0;
            float margin = access.voxel * 2f;
            float chunk = access.voxel * VoxelAccess.Size;

            for (int ci = 0; ci < chunks.Length; ci++)
            {
                float3 min = access.origin + (float3)access.ChunkCoord(ci) * chunk;
                float3 max = min + chunk;
                float2 near = math.clamp(float2.zero, min.xz, max.xz);
                float2 far = math.max(math.abs(min.xz), math.abs(max.xz));
                float highest = hill.BaseHeight(math.length(near)) + hill.noiseAmplitude;
                float lowest = hill.BaseHeight(math.length(far)) - hill.noiseAmplitude;

                bool touchesRock = false;
                for (int i = 0; i < HillShape.RockCount; i++)
                {
                    hill.Rock(i, out var c, out var r);
                    touchesRock |= math.all(c - r - margin < max) && math.all(c + r + margin > min);
                }

                var h = new ChunkHeader { state = ChunkState.Air };
                if (max.y + margin < lowest) { h.state = ChunkState.Solid; solid++; }
                else if ((min.y - margin < highest && highest > hill.noiseAmplitude) || touchesRock) stored.Add(ci);
                chunks[ci] = h;
            }

            foreach (int ci in stored) Allocate(ci);
            var units = new NativeArray<long>(stored.Length, Allocator.TempJob);
            new GenerateJob { voxels = access, hill = hill, list = stored.AsArray(), units = units }
                .Schedule(stored.Length, 1).Complete();

            InitialUnits = (long)solid * VoxelAccess.Volume * 255;
            for (int i = 0; i < units.Length; i++) InitialUnits += units[i];
            foreach (int ci in stored) dirty.Add(ci);

            units.Dispose();
            stored.Dispose();
        }

        void Allocate(int ci)
        {
            var h = chunks[ci];
            h.fill = (byte*)UnsafeUtility.Malloc(VoxelAccess.Volume, 16, Allocator.Persistent);
            h.mat = (byte*)UnsafeUtility.Malloc(VoxelAccess.Volume, 16, Allocator.Persistent);
            h.state = ChunkState.Stored;
            chunks[ci] = h;
            StoredChunks++;
        }

        /// <summary>Boş ya da dolu chunk'ı yazılabilir hale getirir. Dolu olanlar Flush ile üretilir.</summary>
        void Materialize(int ci)
        {
            var state = chunks[ci].state;
            if (state == ChunkState.Stored) return;
            Allocate(ci);
            if (state == ChunkState.Air)
            {
                UnsafeUtility.MemClear(chunks[ci].fill, VoxelAccess.Volume);
                UnsafeUtility.MemClear(chunks[ci].mat, VoxelAccess.Volume);
                return;
            }
            pending.Add(ci);
        }

        /// <summary>Bekleyen dolu chunk'ları paralel üretir. Voxel okuyan her işten önce çağrılır.</summary>
        void Flush()
        {
            if (pending.Count == 0) return;
            var list = new NativeArray<int>(pending.Count, Allocator.TempJob);
            var units = new NativeArray<long>(pending.Count, Allocator.TempJob);
            for (int i = 0; i < pending.Count; i++) list[i] = pending[i];
            new GenerateJob { voxels = access, hill = hill, list = list, units = units, solid = true }.Schedule(list.Length, 1).Complete();
            list.Dispose();
            units.Dispose();
            pending.Clear();
        }

        bool InDims(int3 c) => math.all(c >= 0) && math.all(c < access.dims);

        void Wake(int ci, ulong blocks)
        {
            awake[ci] |= blocks;
            if (active.Add(ci)) waiting.Enqueue(ci);
        }

        /// <summary>Bir işin yazdığı blokları uyandırır ve o chunk'ların mesh'ini kirli sayar.</summary>
        void Remesh(int3 coord, HashSet<int> remesh)
        {
            if (!InDims(coord)) return;
            int ci = access.ChunkIndex(coord);
            if (chunks[ci].state != ChunkState.Air) remesh.Add(ci);
        }

        void Touch(int ci, NativeArray<ulong> wakes, int n, HashSet<int> remesh)
        {
            int3 c = access.ChunkCoord(ci);
            for (int slot = 0; slot < WakeMap.Slots; slot++)
            {
                ulong blocks = wakes[n * WakeMap.Slots + slot];
                if (blocks == 0) continue;
                int3 neighbour = c + WakeMap.Offset(slot);
                if (!InDims(neighbour)) continue;
                int ni = access.ChunkIndex(neighbour);
                Materialize(ni);
                Wake(ni, blocks);
                remesh.Add(ni);
                modified.Add(ni);
                // Görüntüdeki boşluk doldurma 6 voxel öteden etkilenir: üst ve alt komşu da yenilenir.
                if ((blocks & 0xFFFFUL) != 0 && neighbour.y > 0) Remesh(neighbour - new int3(0, 1, 0), remesh);
                if ((blocks >> 48) != 0) Remesh(neighbour + new int3(0, 1, 0), remesh);
            }
        }

        /// <summary>
        /// Fırçanın içinden, merkeze yakın olandan başlayarak tam olarak volume kadar (m³) kum kaldırır.
        /// Kayada aynı miktar daha pahalıdır. Kaldırılan hacmi döndürür.
        /// </summary>
        public double Dig(float3 center, float3 forward, float3 axes, float exponent, float volume, float rockFactor, out float rockShare)
        {
            CompleteSand();
            rockShare = 0f;
            forward = math.normalize(forward);
            float3 side = math.abs(forward.y) > 0.99f ? new float3(1, 0, 0) : math.normalize(math.cross(new float3(0, 1, 0), forward));

            // Yarım küre hacmi = volume olan yarıçapın 1,5 katı içinde yeterince malzeme aranır.
            float nominal = math.pow(volume * 3f / (2f * math.PI), 1f / 3f);
            var brush = new Brush
            {
                center = center,
                forward = forward,
                right = side,
                up = math.cross(forward, side),
                axes = axes,
                exponent = exponent,
                radius = math.max(nominal * 1.5f, access.voxel * 2f),
                budget = (float)(volume / UnitVolume),
                rockCost = 1f / math.max(rockFactor, 0.01f),
            };

            float reach = brush.radius * math.cmax(axes) * (exponent > 2f ? 1.3f : 1f);
            int3 min = math.max((int3)math.floor((center - reach - access.origin) / access.voxel), 0);
            int3 max = math.min((int3)math.floor((center + reach - access.origin) / access.voxel), access.VoxelDims - 1);
            if (math.any(min > max)) return 0;

            var list = new NativeList<int>(Allocator.TempJob);
            for (int y = min.y >> 5; y <= max.y >> 5; y++)
            for (int z = min.z >> 5; z <= max.z >> 5; z++)
            for (int x = min.x >> 5; x <= max.x >> 5; x++)
            {
                int ci = access.ChunkIndex(new int3(x, y, z));
                if (chunks[ci].state == ChunkState.Air) continue;
                // Fırçanın erişemediği chunk'lar boşuna üretilmesin.
                float size = access.voxel * VoxelAccess.Size;
                float3 low = access.origin + new float3(x, y, z) * size;
                if (math.distance(center, math.clamp(center, low, low + size)) > reach) continue;
                Materialize(ci);
                list.Add(ci);
            }
            Flush();

            var histogram = new NativeArray<float>(list.Length * Brush.Buckets, Allocator.TempJob);
            new BrushHistogramJob { voxels = access, brush = brush, min = min, max = max, list = list.AsArray(), histogram = histogram }
                .Schedule(list.Length, 1).Complete();

            int cut = Brush.Buckets - 1;
            float fraction = 1f;
            double sum = 0;
            for (int b = 0; b < Brush.Buckets; b++)
            {
                double inBucket = 0;
                for (int n = 0; n < list.Length; n++) inBucket += histogram[n * Brush.Buckets + b];
                if (inBucket > 0 && sum + inBucket >= brush.budget)
                {
                    cut = b;
                    fraction = (float)((brush.budget - sum) / inBucket);
                    break;
                }
                sum += inBucket;
            }

            var removed = new NativeArray<long>(list.Length, Allocator.TempJob);
            var removedRock = new NativeArray<long>(list.Length, Allocator.TempJob);
            var wakes = new NativeArray<ulong>(list.Length * WakeMap.Slots, Allocator.TempJob);
            new BrushApplyJob
            {
                voxels = access, brush = brush, min = min, max = max, cutBucket = cut, cutFraction = fraction,
                list = list.AsArray(), removed = removed, removedRock = removedRock, wakes = wakes,
            }.Schedule(list.Length, 1).Complete();

            long total = 0, rock = 0;
            for (int n = 0; n < list.Length; n++)
            {
                total += removed[n];
                rock += removedRock[n];
                if (removed[n] > 0) Touch(list[n], wakes, n, dirty);
            }
            Flush();
            RemovedUnits += total;
            rockShare = total > 0 ? (float)rock / total : 0f;

            removed.Dispose();
            removedRock.Dispose();
            wakes.Dispose();
            histogram.Dispose();
            list.Dispose();
            return total * UnitVolume;
        }

        /// <summary>Kumu bir adım ilerletir ve bekler.</summary>
        public void TickSand()
        {
            ScheduleSand();
            CompleteSand();
        }

        /// <summary>Uyanık chunk'lar için bir kum adımını arka planda başlatır.</summary>
        public void ScheduleSand()
        {
            if (sandRunning || waiting.Count == 0) return;
            tick++;

            batch.Clear();
            while (batch.Count < SandLimit && waiting.Count > 0) batch.Add(waiting.Dequeue());

            var groups = new List<int>[8];
            for (int i = 0; i < 8; i++) groups[i] = new List<int>();
            foreach (int ci in batch)
            {
                int3 c = access.ChunkCoord(ci);
                groups[(c.x & 1) | ((c.y & 1) << 1) | ((c.z & 1) << 2)].Add(ci);
                // Kum boş komşuya akabilsin.
                for (int slot = 0; slot < WakeMap.Slots; slot++)
                {
                    int3 n = c + WakeMap.Offset(slot);
                    if (InDims(n) && chunks[access.ChunkIndex(n)].state == ChunkState.Air) Materialize(access.ChunkIndex(n));
                }
            }

            int count = batch.Count;
            sandList = new NativeArray<int>(count, Allocator.TempJob);
            sandBlocks = new NativeArray<ulong>(count, Allocator.TempJob);
            sandWakes = new NativeArray<ulong>(count * WakeMap.Slots, Allocator.TempJob);
            sandFlow = new NativeArray<float4>(count, Allocator.TempJob);
            JobHandle handle = default;
            int offset = 0;
            foreach (var group in groups)
            {
                if (group.Count == 0) continue;
                for (int i = 0; i < group.Count; i++)
                {
                    int ci = group[i];
                    sandList[offset + i] = ci;
                    sandBlocks[offset + i] = awake[ci];
                    awake[ci] = 0;
                    active.Remove(ci);
                }
                var job = new SandJob
                {
                    voxels = access, repose = repose, tick = tick, rollReach = RollReach,
                    list = sandList.GetSubArray(offset, group.Count),
                    blocks = sandBlocks.GetSubArray(offset, group.Count),
                    wakes = sandWakes.GetSubArray(offset * WakeMap.Slots, group.Count * WakeMap.Slots),
                    flow = sandFlow.GetSubArray(offset, group.Count),
                };
                handle = job.Schedule(group.Count, 1, handle);
                offset += group.Count;
            }
            SandHandle = handle;
            sandRunning = true;
        }

        /// <summary>Süren kum adımını bitirir. Kımıldamayan blok uyur.</summary>
        public void CompleteSand()
        {
            if (!sandRunning) return;
            SandHandle.Complete();
            sandRunning = false;
            SandHandle = default;

            flow.Clear();
            for (int n = 0; n < sandList.Length; n++)
            {
                if (sandFlow[n].w <= 0) continue;
                Touch(sandList[n], sandWakes, n, flowDirty);
                flow.Add(sandFlow[n]);
            }
            Flush();
            DisposeSand();
        }

        void DisposeSand()
        {
            sandList.Dispose();
            sandBlocks.Dispose();
            sandWakes.Dispose();
            sandFlow.Dispose();
        }

        /// <summary>Bir noktadaki doluluk (0-1), hücreler arasında yumuşatılmış.</summary>
        public float Density(float3 p)
        {
            float3 q = (p - access.origin) / access.voxel - 0.5f;
            int3 g = (int3)math.floor(q);
            float3 t = q - g;
            float c00 = math.lerp(Fill(g), Fill(g + new int3(1, 0, 0)), t.x);
            float c10 = math.lerp(Fill(g + new int3(0, 1, 0)), Fill(g + new int3(1, 1, 0)), t.x);
            float c01 = math.lerp(Fill(g + new int3(0, 0, 1)), Fill(g + new int3(1, 0, 1)), t.x);
            float c11 = math.lerp(Fill(g + new int3(0, 1, 1)), Fill(g + new int3(1, 1, 1)), t.x);
            return math.lerp(math.lerp(c00, c10, t.y), math.lerp(c01, c11, t.y), t.z) / 255f;
        }

        float Fill(int3 g)
        {
            access.ReadForMesh(g, out byte f, out _);
            return f;
        }

        /// <summary>Tepeye ışın atar. Zemin (y &lt; 0) isabet sayılmaz.</summary>
        public bool Raycast(float3 origin, float3 direction, float range, out float3 hit)
        {
            direction = math.normalize(direction);
            float step = access.voxel * 0.4f;
            for (float d = 0f; d <= range; d += step)
            {
                hit = origin + direction * d;
                if (hit.y < 0f) break;
                if (Density(hit) >= 0.5f) return true;
            }
            hit = default;
            return false;
        }

        /// <summary>Korunum denetimi: ilk miktar - kaldırılan - kalan. Sıfır olmalıdır.</summary>
        public long ConservationError()
        {
            CompleteSand();
            long remaining = 0;
            for (int ci = 0; ci < chunks.Length; ci++)
            {
                var h = chunks[ci];
                if (h.state == ChunkState.Solid) remaining += (long)VoxelAccess.Volume * 255;
                else if (h.state == ChunkState.Stored)
                    for (int i = 0; i < VoxelAccess.Volume; i++) remaining += h.fill[i];
            }
            return InitialUnits - RemovedUnits - remaining;
        }

        public void WakeAll()
        {
            for (int ci = 0; ci < chunks.Length; ci++)
                if (chunks[ci].state == ChunkState.Stored) Wake(ci, ulong.MaxValue);
        }

        public void Dispose()
        {
            if (!chunks.IsCreated) return;
            if (sandRunning)
            {
                SandHandle.Complete();
                sandRunning = false;
                DisposeSand();
            }
            foreach (var h in chunks)
            {
                if (h.state != ChunkState.Stored) continue;
                UnsafeUtility.Free(h.fill, Allocator.Persistent);
                UnsafeUtility.Free(h.mat, Allocator.Persistent);
            }
            chunks.Dispose();
            awake.Dispose();
        }
    }
}
