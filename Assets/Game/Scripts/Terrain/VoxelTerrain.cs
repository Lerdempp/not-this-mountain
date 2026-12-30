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
    /// Voxel dünyasının sahnedeki görüntüsü. Her karede: biten collider ve mesh işleri uygulanır,
    /// kazma istekleri ve kum yürütülür, kirlenen chunk'lar için yeni mesh işleri başlatılır.
    /// </summary>
    public class VoxelTerrain : MonoBehaviour
    {
        const int BatchSize = 48;
        const float FlowSpeed = 4f;   // m/sn

        class ChunkView
        {
            public GameObject go;
            public MeshFilter filter;
            public MeshRenderer renderer;
            public MeshCollider collider;
            public readonly Mesh[] meshes = new Mesh[2];
            public int current;
            public int triangles;
        }

        struct BakeJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<EntityId> meshes;
            public void Execute(int i) => Physics.BakeMesh(meshes[i], false);
        }

        public VoxelWorld World { get; private set; }
        /// <summary>Kum yürütülmeden önce kazma isteklerinin işlendiği an.</summary>
        public event Action Simulating;
        public int Triangles { get; private set; }

        readonly Dictionary<int, ChunkView> views = new Dictionary<int, ChunkView>();
        readonly NativeList<TerrainVertex>[] vertices = new NativeList<TerrainVertex>[BatchSize];
        readonly NativeList<int>[] indices = new NativeList<int>[BatchSize];
        readonly int[] meshing = new int[BatchSize];
        readonly List<(ChunkView view, int slot)> baking = new List<(ChunkView, int)>();
        readonly List<int> order = new List<int>();
        int meshingCount;
        JobHandle meshHandle, bakeHandle;
        NativeArray<EntityId> bakeIds;
        Material material;
        float sandClock;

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
            // İlk kurulum tek karede tamamlanır.
            while (World.dirty.Count > 0 || meshingCount > 0 || baking.Count > 0)
            {
                FinishBake();
                FinishMeshing();
                StartMeshing();
            }
        }

        void Update()
        {
            if (World == null) return;
            FinishBake();
            FinishMeshing();

            Simulating?.Invoke();

            float step = World.access.voxel / FlowSpeed;
            // Karede en fazla bir adım: yavaş karede kum işi ikiye katlanmasın.
            sandClock = Mathf.Min(sandClock + Time.deltaTime, step);
            if (sandClock >= step)
            {
                sandClock = 0;
                World.TickSand();
                FlowTicked?.Invoke(World.flow);
            }

            StartMeshing();
            JobHandle.ScheduleBatchedJobs();
        }

        public event Action<List<float4>> FlowTicked;

        void StartMeshing()
        {
            if (World.dirty.Count == 0 || meshingCount > 0) return;
            order.Clear();
            order.AddRange(World.dirty);
            if (order.Count > BatchSize && Camera.main != null)
            {
                float3 eye = Camera.main.transform.position;
                var access = World.access;
                float size = access.voxel * VoxelAccess.Size;
                float Distance(int ci) => math.distancesq(eye, access.origin + ((float3)access.ChunkCoord(ci) + 0.5f) * size);
                order.Sort((a, b) => Distance(a).CompareTo(Distance(b)));
            }

            meshingCount = Mathf.Min(order.Count, BatchSize);
            meshHandle = default;
            for (int i = 0; i < meshingCount; i++)
            {
                meshing[i] = order[i];
                World.dirty.Remove(order[i]);
                var job = new SurfaceNetsJob { voxels = World.access, chunk = order[i], vertices = vertices[i], indices = indices[i] };
                meshHandle = JobHandle.CombineDependencies(meshHandle, job.Schedule());
            }
        }

        void FinishMeshing()
        {
            if (meshingCount == 0) return;
            meshHandle.Complete();
            baking.Clear();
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
                    view.go.SetActive(false);
                    continue;
                }

                var mesh = view.meshes[1 - view.current];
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
                baking.Add((view, i));
            }
            meshingCount = 0;

            if (baking.Count == 0) return;
            bakeIds = new NativeArray<EntityId>(baking.Count, Allocator.Persistent);
            for (int i = 0; i < baking.Count; i++) bakeIds[i] = baking[i].view.meshes[1 - baking[i].view.current].GetEntityId();
            bakeHandle = new BakeJob { meshes = bakeIds }.Schedule(baking.Count, 1);
        }

        void FinishBake()
        {
            if (baking.Count == 0) return;
            bakeHandle.Complete();
            foreach (var (view, _) in baking)
            {
                view.current = 1 - view.current;
                view.go.SetActive(true);
                view.filter.sharedMesh = view.meshes[view.current];
                view.collider.sharedMesh = view.meshes[view.current];
            }
            baking.Clear();
            bakeIds.Dispose();
        }

        ChunkView CreateView(int ci)
        {
            var go = new GameObject("Chunk " + ci);
            go.transform.SetParent(transform, false);
            var view = new ChunkView
            {
                go = go,
                filter = go.AddComponent<MeshFilter>(),
                renderer = go.AddComponent<MeshRenderer>(),
                collider = go.AddComponent<MeshCollider>(),
            };
            view.renderer.sharedMaterial = material;
            for (int i = 0; i < 2; i++)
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
            foreach (var view in views.Values)
            {
                Destroy(view.go);
                Destroy(view.meshes[0]);
                Destroy(view.meshes[1]);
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
