using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace BDY
{
    /// <summary>
    /// Voxel dünyasının sahnedeki görüntüsü. Kum ve mesh işleri kare boyunca arka planda sürer;
    /// bir sonraki karede sonuçları uygulanır, kazma istekleri yürütülür ve yenileri başlatılır.
    /// </summary>
    public class VoxelTerrain : MonoBehaviour
    {
        const int BatchSize = 48;
        // Kazıdan hemen sonra kum yavaş akar (çukur görünsün); kayma sürerse hızlanır.
        const float SlowFlow = 3f, FastFlow = 8f;   // m/sn
        const float SlowSeconds = 2f, SpeedUpSeconds = 3f;
        const float FlowRemeshInterval = 0.1f;
        const float ColliderRange = 10f;     // bu kadar yakındaki chunk'ların collider'ı yenilenir
        const int StaleBakesPerFrame = 8;
        // Oynarken bir karede en çok bu kadar mesh yenilenir; kurulum sınırsızdır.
        const int MaxMeshPerFrame = 12;

        class ChunkView
        {
            public GameObject go;
            public MeshFilter filter;
            public MeshRenderer renderer;
            public MeshCollider collider;
            // Görünen, collider'ın kullandığı ve yazılacak olan mesh ayrı ayrı durur.
            public readonly Mesh[] meshes = new Mesh[3];
            public int visual = -1, solid = -1;
            public int triangles;
            public Vector3 center;
        }

        struct BakeJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<EntityId> meshes;
            public void Execute(int i) => Physics.BakeMesh(meshes[i], false);
        }

        public VoxelWorld World { get; private set; }
        /// <summary>Kum yürütülmeden önce kazma isteklerinin işlendiği an.</summary>
        public event Action Simulating;
        public event Action<List<float4>> FlowTicked;
        public int Triangles { get; private set; }

        readonly Dictionary<int, ChunkView> views = new Dictionary<int, ChunkView>();
        readonly NativeList<TerrainVertex>[] vertices = new NativeList<TerrainVertex>[BatchSize];
        readonly NativeList<int>[] indices = new NativeList<int>[BatchSize];
        readonly int[] meshing = new int[BatchSize];
        readonly List<(ChunkView view, int mesh)> baking = new List<(ChunkView, int)>();
        /// <summary>Görünümü yenilenmiş ama collider'ı eski kalan chunk'lar.</summary>
        readonly HashSet<ChunkView> stale = new HashSet<ChunkView>();
        readonly List<ChunkView> fresh = new List<ChunkView>();
        readonly List<int> order = new List<int>();
        int meshingCount;
        JobHandle meshHandle, bakeHandle;
        NativeArray<EntityId> bakeIds;
        Material material;
        float slideAge;          // son kazıdan beri geçen süre
        long lastRemoved;
        float sandClock, flowRemeshClock;
        // Kum ve mesh işi, ana iş parçacığını beklettiği süreye göre kısılır ya da açılır.
        const float SandBudgetMs = 3f, MeshBudgetMs = 4f;
        int meshLimit = BatchSize;
        readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();

        static int Adapt(int limit, double spent, float budget, int min, int max) =>
            spent > budget ? Mathf.Max(min, (int)(limit * 0.7f)) :
            spent < budget * 0.6f ? Mathf.Min(max, limit + limit / 8 + 1) : limit;

        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
        };

        public void Build(GameConfig config, float voxelSize)
        {
            Clear();
            material = config.terrainMaterial;
            World = new VoxelWorld(voxelSize, config.hillHeight, config.sand.reposeAngle);
            for (int i = 0; i < BatchSize; i++)
            {
                if (!vertices[i].IsCreated) vertices[i] = new NativeList<TerrainVertex>(Allocator.Persistent);
                if (!indices[i].IsCreated) indices[i] = new NativeList<int>(Allocator.Persistent);
            }
            MeshEverything();
        }

        /// <summary>Bekleyen bütün mesh ve collider işlerini tek karede bitirir (kurulum ve yükleme).</summary>
        public void MeshEverything()
        {
            meshLimit = BatchSize;
            while (World.dirty.Count > 0 || meshingCount > 0 || baking.Count > 0)
            {
                FinishBake();
                FinishMeshing(true);
                ScheduleBake();
                StartMeshing();
            }
        }

        void Update()
        {
            if (World == null) return;
            FinishBake();

            if (World.SandRunning)
            {
                watch.Restart();
                World.SandHandle.Complete();
                World.SandLimit = Adapt(World.SandLimit, watch.Elapsed.TotalMilliseconds, SandBudgetMs, 48, VoxelWorld.MaxSandChunks);
            }

            bool meshed = meshingCount > 0;
            watch.Restart();
            FinishMeshing(false);
            double meshMs = watch.Elapsed.TotalMilliseconds;

            World.CompleteSand();
            if (World.flow.Count > 0)
            {
                FlowTicked?.Invoke(World.flow);
                World.flow.Clear();
            }

            Simulating?.Invoke();

            slideAge = World.RemovedUnits != lastRemoved ? 0f : slideAge + Time.deltaTime;
            lastRemoved = World.RemovedUnits;
            float hurry = Mathf.Clamp01((slideAge - SlowSeconds) / SpeedUpSeconds);
            World.RollReach = Mathf.RoundToInt(hurry * VoxelWorld.MaxRollReach);
            float step = World.access.voxel / Mathf.Lerp(SlowFlow, FastFlow, hurry);
            // Karede en fazla bir adım: yavaş karede kum işi ikiye katlanmasın.
            sandClock = Mathf.Min(sandClock + Time.deltaTime, step);
            if (sandClock >= step)
            {
                sandClock = 0;
                World.ScheduleSand();
            }

            flowRemeshClock += Time.deltaTime;
            if (flowRemeshClock >= FlowRemeshInterval)
            {
                flowRemeshClock = 0;
                World.dirty.UnionWith(World.flowDirty);
                World.flowDirty.Clear();
            }

            ScheduleBake();
            watch.Restart();
            StartMeshing();
            if (meshed) meshLimit = Adapt(meshLimit, meshMs + watch.Elapsed.TotalMilliseconds, MeshBudgetMs, 8, MaxMeshPerFrame);
            JobHandle.ScheduleBatchedJobs();
        }

        void StartMeshing()
        {
            if (World.dirty.Count == 0 || meshingCount > 0) return;
            order.Clear();
            order.AddRange(World.dirty);
            if (order.Count > meshLimit && Camera.main != null)
            {
                float3 eye = Camera.main.transform.position;
                var access = World.access;
                float size = access.voxel * VoxelAccess.Size;
                float Distance(int ci) => math.distancesq(eye, access.origin + ((float3)access.ChunkCoord(ci) + 0.5f) * size);
                order.Sort((a, b) => Distance(a).CompareTo(Distance(b)));
            }

            meshingCount = Mathf.Min(order.Count, meshLimit);
            meshHandle = default;
            for (int i = 0; i < meshingCount; i++)
            {
                meshing[i] = order[i];
                World.dirty.Remove(order[i]);
                var job = new SurfaceNetsJob
                {
                    voxels = World.access, chunk = order[i], vertices = vertices[i], indices = indices[i],
                    eye = Camera.main != null ? (float3)Camera.main.transform.position : new float3(0, -1000, 0),
                };
                // Mesh, süren kum adımı bittikten sonra okur.
                meshHandle = JobHandle.CombineDependencies(meshHandle, job.Schedule(World.SandHandle));
            }
        }

        bool Near(ChunkView view)
        {
            var camera = Camera.main;
            if (camera == null) return true;
            float range = ColliderRange + World.access.voxel * VoxelAccess.Size * 0.87f;
            return (camera.transform.position - view.center).sqrMagnitude < range * range;
        }

        void FinishMeshing(bool bakeAll)
        {
            if (meshingCount == 0) return;
            meshHandle.Complete();
            for (int i = 0; i < meshingCount; i++)
            {
                int ci = meshing[i];
                int count = indices[i].Length;
                if (!views.TryGetValue(ci, out var view))
                {
                    if (count == 0) continue;
                    view = CreateView(ci);
                }
                if (count == 0)
                {
                    Triangles -= view.triangles;
                    view.triangles = 0;
                    view.visual = view.solid = -1;
                    view.filter.sharedMesh = null;
                    view.collider.sharedMesh = null;
                    stale.Remove(view);
                    view.go.SetActive(false);
                    continue;
                }

                int target = 0;
                while (target == view.visual || target == view.solid) target++;
                var mesh = view.meshes[target];
                mesh.Clear();
                mesh.SetVertexBufferParams(vertices[i].Length, Layout);
                mesh.SetVertexBufferData(vertices[i].AsArray(), 0, 0, vertices[i].Length);
                mesh.SetIndexBufferParams(count, IndexFormat.UInt32);
                mesh.SetIndexBufferData(indices[i].AsArray(), 0, 0, count);
                mesh.subMeshCount = 1;
                mesh.SetSubMesh(0, new SubMeshDescriptor(0, count));
                mesh.RecalculateBounds();
                Triangles += count / 3 - view.triangles;
                view.triangles = count / 3;

                view.visual = target;
                view.filter.sharedMesh = mesh;
                view.go.SetActive(true);
                if (bakeAll || Near(view)) fresh.Add(view);
                else stale.Add(view);
            }
            meshingCount = 0;
        }

        /// <summary>Yakındaki chunk'ların collider'ını arka planda hazırlar.</summary>
        void ScheduleBake()
        {
            if (baking.Count > 0) return;
            foreach (var view in fresh) baking.Add((view, view.visual));
            fresh.Clear();

            int added = 0;
            foreach (var view in stale)
            {
                if (added >= StaleBakesPerFrame) break;
                if (view.visual < 0 || !Near(view) || baking.Exists(b => b.view == view)) continue;
                baking.Add((view, view.visual));
                added++;
            }
            if (baking.Count == 0) return;

            bakeIds = new NativeArray<EntityId>(baking.Count, Allocator.Persistent);
            for (int i = 0; i < baking.Count; i++) bakeIds[i] = baking[i].view.meshes[baking[i].mesh].GetEntityId();
            bakeHandle = new BakeJob { meshes = bakeIds }.Schedule(baking.Count, 1);
        }

        void FinishBake()
        {
            if (baking.Count == 0) return;
            bakeHandle.Complete();
            foreach (var (view, mesh) in baking)
            {
                view.solid = mesh;
                view.collider.sharedMesh = view.meshes[mesh];
                if (view.visual == mesh) stale.Remove(view);
                else stale.Add(view);
            }
            baking.Clear();
            bakeIds.Dispose();
        }

        ChunkView CreateView(int ci)
        {
            var go = new GameObject("Chunk " + ci);
            go.transform.SetParent(transform, false);
            var access = World.access;
            var view = new ChunkView
            {
                go = go,
                filter = go.AddComponent<MeshFilter>(),
                renderer = go.AddComponent<MeshRenderer>(),
                collider = go.AddComponent<MeshCollider>(),
                center = access.origin + ((float3)access.ChunkCoord(ci) + 0.5f) * (access.voxel * VoxelAccess.Size),
            };
            view.renderer.sharedMaterial = material;
            for (int i = 0; i < view.meshes.Length; i++)
            {
                view.meshes[i] = new Mesh { name = go.name };
                view.meshes[i].MarkDynamic();
            }
            views.Add(ci, view);
            return view;
        }

        void Clear()
        {
            meshHandle.Complete();
            meshingCount = 0;
            if (baking.Count > 0)
            {
                bakeHandle.Complete();
                bakeIds.Dispose();
                baking.Clear();
            }
            fresh.Clear();
            stale.Clear();
            foreach (var view in views.Values)
            {
                Destroy(view.go);
                foreach (var mesh in view.meshes) Destroy(mesh);
            }
            views.Clear();
            Triangles = 0;
            World?.Dispose();
            World = null;
        }

        void OnDestroy()
        {
            Clear();
            for (int i = 0; i < BatchSize; i++)
            {
                if (vertices[i].IsCreated) vertices[i].Dispose();
                if (indices[i].IsCreated) indices[i].Dispose();
            }
        }
    }
}
