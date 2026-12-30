using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace BDY
{
    /// <summary>Kum akışının yürütülmesi (kurallar SandFlowJobs.cs'te).</summary>
    public unsafe partial class VoxelWorld
    {
        const int Substeps = 3;
        const float SubstepTime = 1f / 180f;    // bir adım 1/60 sn'lik akıştır
        const float WaveSpeed = 6f;             // m/sn
        const float MaxTransfer = 40f;          // bir alt adımda komşu başına (1/255 voxel)
        const float Damping = 0.9f;
        // Son kazıdan 4 sn sonra akış yavaşlamaya başlar, 15. sn.de kum donar: kalan kayma adım başına
        // milimetre altıdır, görülmez ama yüzlerce sütunu boş yere uyanık tutar.
        const int CalmAfter = 240, StillAfter = 900;
        const int Headroom = 24;                // bir adımda yüzeyin değişebileceğinden bol pay (voxel)
        public const float StepSeconds = 1f / 60f;
        // Asılı kumun dökülmesi: sütun başına hız (m/sn) ve asılı kum çoksa hızlanma (1/sn).
        const float FallSpeed = 3f, FallGain = 2.5f;
        const float ThinSheet = 0.5f;   // bundan ince asılı kum tabaka olarak düşer (m)

        /// <summary>Kumu hareket eden karolar (chunk'ın x,z'si).</summary>
        public readonly HashSet<int> active = new HashSet<int>();
        /// <summary>Son adımda asılı kumdan kopan tanecikler; okuyan temizler.</summary>
        public readonly List<SandDrop> drops = new List<SandDrop>();
        readonly HashSet<int> falling = new HashSet<int>();   // asılı kumu dökülen karolar
        NativeQueue<SandDrop> dropQueue;
        int tick;
        float phase;

        SandGrid grid;
        NativeArray<int> surface, run, container, delta;
        NativeArray<float> flow8, accept;
        NativeArray<byte> working;
        bool[] stale;                            // voxelleri değişti, sütunlar yeniden okunacak
        int calmClock;                           // son uyandırmadan beri atılan adım
        readonly HashSet<int> step = new HashSet<int>(), lastStep = new HashSet<int>();

        // Arka planda süren kum adımı.
        bool sandRunning;
        NativeArray<int> sandList;
        NativeArray<SandChange> sandChanges;

        public JobHandle SandHandle { get; private set; }
        public bool SandRunning => sandRunning;
        /// <summary>Uyanık karo sayısı.</summary>
        public int AwakeChunks => active.Count;

        void CreateSand()
        {
            grid = new SandGrid { tiles = access.dims.xz };
            int columns = grid.Size.x * grid.Size.y;
            surface = new NativeArray<int>(columns, Allocator.Persistent);
            run = new NativeArray<int>(columns, Allocator.Persistent);
            container = new NativeArray<int>(columns, Allocator.Persistent);
            delta = new NativeArray<int>(columns, Allocator.Persistent);
            flow8 = new NativeArray<float>(columns * 8, Allocator.Persistent);
            accept = new NativeArray<float>(columns, Allocator.Persistent);
            working = new NativeArray<byte>(grid.tiles.x * grid.tiles.y, Allocator.Persistent);
            dropQueue = new NativeQueue<SandDrop>(Allocator.Persistent);
            stale = new bool[working.Length];
            for (int t = 0; t < stale.Length; t++) stale[t] = true;
        }

        /// <summary>Chunk'ın voxelleri değişti: sütunları yeniden okunsun ve akabiliyorsa aksın.</summary>
        void Wake(int ci)
        {
            int3 c = access.ChunkCoord(ci);
            int t = c.x + grid.tiles.x * c.z;
            stale[t] = true;
            active.Add(t);
            calmClock = 0;
        }

        public void WakeAll()
        {
            for (int ci = 0; ci < chunks.Length; ci++)
                if (chunks[ci].state == ChunkState.Stored) Wake(ci);
        }

        /// <summary>Kumu bir adım ilerletir ve bekler.</summary>
        public void TickSand()
        {
            ScheduleSand();
            CompleteSand();
        }

        /// <summary>Uyanık karolar ve komşuları için bir kum adımını arka planda başlatır.</summary>
        public void ScheduleSand(float seconds = StepSeconds)
        {
            if (sandRunning) return;
            if (calmClock >= StillAfter) active.Clear();
            if (active.Count == 0) return;

            step.Clear();
            foreach (int t in active)
            {
                int2 c = grid.TileCoord(t);
                for (int z = math.max(c.y - 1, 0); z <= math.min(c.y + 1, grid.tiles.y - 1); z++)
                for (int x = math.max(c.x - 1, 0); x <= math.min(c.x + 1, grid.tiles.x - 1); x++)
                    step.Add(x + grid.tiles.x * z);
            }
            // Adımdan çıkan karoların akış hızı unutulur.
            foreach (int t in lastStep)
            {
                if (step.Contains(t)) continue;
                working[t] = 0;
                int2 first = grid.First(t);
                for (int z = 0; z < SandGrid.Tile; z++)
                    flow8.GetSubArray(grid.Index(first + new int2(0, z)) * 8, SandGrid.Tile * 8).AsSpan().Clear();
            }
            lastStep.Clear();
            lastStep.UnionWith(step);
            foreach (int t in step) working[t] = 1;

            drops.Clear();
            ReadStale(seconds);

            var list = new NativeArray<int>(step.Count, Allocator.TempJob);
            int n = 0;
            foreach (int t in step)
            {
                list[n++] = t;
                MaterializeAround(t);
            }
            Flush();
            sandList = list;
            sandChanges = new NativeArray<SandChange>(list.Length, Allocator.TempJob);

            float gain = math.square(WaveSpeed * SubstepTime / access.voxel);
            float calm = math.saturate((calmClock++ - CalmAfter) / (float)(StillAfter - CalmAfter));
            var flowJob = new SandFlowJob
            {
                grid = grid, list = list, working = working, surface = surface, run = run, flow = flow8,
                gain = gain, limit = MaxTransfer, damping = math.lerp(Damping, 0.6f, calm),
                resting = repose * 255f, moving = repose * math.lerp(0.82f, 1f, calm) * 255f,
            };
            JobHandle handle = default;
            for (int s = 0; s < Substeps; s++)
            {
                handle = flowJob.Schedule(list.Length, 1, handle);
                handle = new SandGateJob { grid = grid, list = list, surface = surface, container = container, flow = flow8, accept = accept }.Schedule(list.Length, 1, handle);
                handle = new SandLimitJob { grid = grid, list = list, accept = accept, flow = flow8 }.Schedule(list.Length, 1, handle);
                handle = new SandApplyJob { grid = grid, list = list, flow = flow8, surface = surface, run = run, delta = delta }.Schedule(list.Length, 1, handle);
            }
            SandHandle = new SandWriteJob { voxels = access, grid = grid, list = list, surface = surface, delta = delta, changes = sandChanges }
                .Schedule(list.Length, 1, handle);
            sandRunning = true;
        }

        /// <summary>Voxelleri değişen karoların sütunlarını okur; altı boşalan kum burada oturur.</summary>
        void ReadStale(float seconds)
        {
            var list = new NativeList<int>(Allocator.TempJob);
            foreach (int t in step)
                if (stale[t]) list.Add(t);
            if (list.Length > 0)
            {
                // Yüzeyin altındaki ilk dolu chunk da okunabilir olsun.
                foreach (int t in list)
                {
                    int2 c = grid.TileCoord(t);
                    for (int y = access.dims.y - 1; y >= 0; y--)
                    {
                        int ci = access.ChunkIndex(new int3(c.x, y, c.y));
                        if (chunks[ci].state != ChunkState.Solid) continue;
                        Materialize(ci);
                        break;
                    }
                }
                Flush();
                var results = new NativeArray<SandRead>(list.Length, Allocator.TempJob);
                phase += seconds * 2f;
                new SandReadJob
                {
                    voxels = access, hill = hill, grid = grid, list = list.AsArray(),
                    surface = surface, run = run, container = container, results = results,
                    seconds = seconds, speed = FallSpeed / access.voxel * 255f, gain = FallGain, thin = ThinSheet / access.voxel * 255f,
                    phase = phase, tick = tick++, drops = dropQueue.AsParallelWriter(),
                }.Schedule(list.Length, 1).Complete();
                for (int i = 0; i < list.Length; i++)
                {
                    int t = list[i];
                    var result = results[i];
                    if (result.high >= 0) MarkChanged(t, result.low, result.high, result.border);
                    stale[t] = result.falling;   // dökülen karo her adımda yeniden okunur
                    if (result.falling)
                    {
                        falling.Add(t);
                        calmClock = 0;
                    }
                    // Kum durunca altı boşalan kaya var mı bakılır.
                    else if (falling.Remove(t) || result.high >= 0) CheckRocksInTile(t);
                }
                results.Dispose();
                while (dropQueue.TryDequeue(out var drop)) drops.Add(drop);
            }
            list.Dispose();
        }

        /// <summary>Kum akabileceği chunk'lar adımdan önce yazılabilir olur.</summary>
        void MaterializeAround(int t)
        {
            int2 first = grid.First(t), c = grid.TileCoord(t);
            int low = int.MaxValue, high = 0;
            for (int z = 0; z < SandGrid.Tile; z++)
            {
                int i = grid.Index(first + new int2(0, z));
                for (int x = 0; x < SandGrid.Tile; x++, i++)
                {
                    low = math.min(low, surface[i]);
                    high = math.max(high, surface[i]);
                }
            }
            int from = math.max(low / 255 - Headroom, 0) / VoxelAccess.Size;
            int to = math.min((high / 255 + Headroom) / VoxelAccess.Size, access.dims.y - 1);
            for (int y = from; y <= to; y++)
            {
                int ci = access.ChunkIndex(new int3(c.x, y, c.y));
                var state = chunks[ci].state;
                if (state == ChunkState.Stored) continue;
                // Yeni açılan dolu chunk'ın malzemesi ancak üretilince bilinir: sütunlar yeniden okunsun.
                if (state == ChunkState.Solid) stale[t] = true;
                Materialize(ci);
            }
        }

        /// <summary>Süren kum adımını bitirir. Kımıldamayan karo uyur.</summary>
        public void CompleteSand()
        {
            if (!sandRunning) return;
            SandHandle.Complete();
            sandRunning = false;
            SandHandle = default;

            flow.Clear();
            active.Clear();
            for (int n = 0; n < sandList.Length; n++)
            {
                var change = sandChanges[n];
                if (change.high < 0) continue;
                active.Add(sandList[n]);
                MarkChanged(sandList[n], change.low, change.high, change.border);
                if (change.moved > 0) flow.Add(new float4(change.at, change.moved));
            }
            active.UnionWith(falling);
            sandList.Dispose();
            sandChanges.Dispose();
            // Kum adımın sonunda nerede kaldıysa altı boşalan kaya ona göre çöker.
            CollapseRocks();
        }

        /// <summary>Değişen chunk'ların mesh'i yenilenir ve kayda yazılır.</summary>
        void MarkChanged(int t, int low, int high, int border)
        {
            int2 c = grid.TileCoord(t);
            // Görüntüdeki boşluk doldurma birkaç voxel öteden etkilenir.
            int from = math.max(low - 6, 0) / VoxelAccess.Size;
            int to = math.min((high + 6) / VoxelAccess.Size, access.dims.y - 1);
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx < 0 && (border & 1) == 0 || dx > 0 && (border & 2) == 0) continue;
                if (dz < 0 && (border & 4) == 0 || dz > 0 && (border & 8) == 0) continue;
                int2 n = c + new int2(dx, dz);
                if (math.any(n < 0) || math.any(n >= grid.tiles)) continue;
                for (int y = from; y <= to; y++)
                {
                    int ci = access.ChunkIndex(new int3(n.x, y, n.y));
                    if (chunks[ci].state != ChunkState.Stored) continue;
                    flowDirty.Add(ci);
                    modified.Add(ci);
                }
            }
        }

        void DisposeSand()
        {
            if (sandRunning)
            {
                SandHandle.Complete();
                sandRunning = false;
                sandList.Dispose();
                sandChanges.Dispose();
            }
            surface.Dispose();
            run.Dispose();
            container.Dispose();
            delta.Dispose();
            flow8.Dispose();
            accept.Dispose();
            working.Dispose();
            dropQueue.Dispose();
        }
    }
}
