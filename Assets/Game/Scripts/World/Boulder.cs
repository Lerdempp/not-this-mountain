using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace BDY
{
    /// <summary>
    /// Araziden kopmuş iri kaya: düşen, yuvarlanan gerçek fizik objesi. Kendi voxellerini taşıdığı için
    /// kazılır; çok sert çarparsa birkaç iri parçaya ayrılır.
    /// </summary>
    public class Boulder : MonoBehaviour
    {
        const float Density = 1600f;            // kg/m³
        const float BreakSpeed = 11f;           // m/sn; yaklaşık 6 m'lik düşüş
        const float BreakVolume = 4f;           // bundan küçük kaya kırılmaz (m³)
        const float LoudSpeed = 3f;
        const int HullDirections = 96;

        public RockGrid Grid { get; private set; }
        /// <summary>Ağırlık merkezinin ızgaradaki yeri (m).</summary>
        public float3 Pivot { get; private set; }
        public Rigidbody Body { get; private set; }
        public MeshCollider Shape { get; private set; }
        public float Radius { get; private set; }
        public float Volume { get; private set; }
        /// <summary>Çarpışma gövdesinin yüzleri (yön, uzaklık) ve kutusu, ağırlık merkezine göre.</summary>
        public NativeArray<float4> Planes;
        public Bounds Bounds => mesh.bounds;
        /// <summary>Arazide işaretlediği voxeller ve o anki yeri.</summary>
        public NativeList<int3> Stamped;
        public Vector3 StampedAt { get; private set; }
        public Quaternion StampedRotation { get; private set; }
        public float StampedTime { get; private set; }
        public bool ShatterPending { get; set; }
        /// <summary>Sert çarpma: yeri ve hızı.</summary>
        public event Action<Vector3, float> Hit;

        VoxelTerrain terrain;
        const float GroundReach = 0.5f;         // zemin bu kadar yakında değişirse uyanır (m)
        float voxel, wake;
        bool groundChanged;
        bool follows;                           // misafirde: hareketi ev sahibi hesaplar
        Vector3 targetPosition;
        Quaternion targetRotation;
        const float FollowSharpness = 16f;
        /// <summary>Voxelleri her değiştiğinde artar.</summary>
        public int Version { get; private set; }
        const float WakeGap = 0.05f;            // kayalar aynı karede değil, sırayla uyanır (sn)
        static float lastWake;
        MeshFilter filter;
        Mesh mesh, hull;

        /// <summary>origin: ızgaranın (0,0,0) köşesinin dünyadaki yeri.</summary>
        public static Boulder Create(RockGrid grid, Vector3 origin, Quaternion rotation, VoxelTerrain terrain, Material material)
        {
            var boulder = new GameObject("Kaya").AddComponent<Boulder>();
            boulder.Grid = grid;
            boulder.terrain = terrain;
            terrain.GroundChanged += boulder.OnGroundChanged;
            boulder.voxel = terrain.World.access.voxel;
            boulder.Stamped = new NativeList<int3>(Allocator.Persistent);
            boulder.filter = boulder.gameObject.AddComponent<MeshFilter>();
            boulder.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
            boulder.Shape = boulder.gameObject.AddComponent<MeshCollider>();
            boulder.Shape.convex = true;
            boulder.Pivot = grid.Centre() * boulder.voxel;
            boulder.transform.SetPositionAndRotation(origin + rotation * (Vector3)boulder.Pivot, rotation);
            boulder.Body = boulder.gameObject.AddComponent<Rigidbody>();
            boulder.Body.angularDamping = 0.25f;
            boulder.Body.interpolation = RigidbodyInterpolation.Interpolate;
            boulder.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            // Kumun içinde doğarsa fırlamasın, yavaşça çıksın.
            boulder.Body.maxDepenetrationVelocity = 1.5f;
            boulder.Rebuild();
            return boulder;
        }

        /// <summary>Izgaranın köşesi, dünyada.</summary>
        public Vector3 Origin => Body.position - Body.rotation * (Vector3)Pivot;

        /// <summary>Dünya noktası, ızgara voxeli biriminde.</summary>
        public float3 ToGrid(Vector3 world) => ((float3)(Quaternion.Inverse(Body.rotation) * (world - Body.position)) + Pivot) / voxel;

        /// <summary>Voxeller değişti: ağırlık merkezi, görüntü ve çarpışma yeniden kurulur.</summary>
        public void Rebuild()
        {
            Version++;
            float3 pivot = Grid.Centre() * voxel;
            // Voxeller dünyada yerinde kalsın: merkez kaydıysa obje de kayar.
            var position = transform.position + transform.rotation * (Vector3)(pivot - Pivot);
            Pivot = pivot;
            transform.position = Body.position = position;

            if (mesh != null) Destroy(mesh);
            if (hull != null) Destroy(hull);
            mesh = RockMesher.Build(Grid, voxel, Pivot);
            filter.sharedMesh = mesh;
            if (!Planes.IsCreated) Planes = new NativeArray<float4>(HullDirections, Allocator.Persistent);
            hull = Hull(mesh, Planes);
            // Bu kayanın üstünde duran başka kaya da dengesini yeniden bulsun.
            if (Shape.sharedMesh != null) terrain.ReportGround(Shape.bounds);
            Shape.sharedMesh = null;
            Shape.sharedMesh = hull;

            Volume = (float)(Grid.Units() * terrain.World.UnitVolume);
            Radius = mesh.bounds.extents.magnitude;
            Body.mass = Mathf.Max(1f, Volume * Density);
            Body.ResetCenterOfMass();
            Body.ResetInertiaTensor();
            Body.WakeUp();
            StampedTime = 0;
            StampedAt = Vector3.positiveInfinity;
        }

        /// <summary>Her yöndeki en uç köşelerden dışbükey çarpışma gövdesi: PhysX'in 255 yüz sınırına sığar.</summary>
        static Mesh Hull(Mesh mesh, NativeArray<float4> planes)
        {
            var vertices = mesh.vertices;
            var points = new HashSet<Vector3>();
            using (var native = new NativeArray<Vector3>(vertices, Allocator.TempJob))
            using (var tips = new NativeArray<int>(HullDirections, Allocator.TempJob))
            {
                new RockHullJob { vertices = native.Reinterpret<float3>(), planes = planes, tips = tips }.Run();
                foreach (int tip in tips) points.Add(tip < 0 ? Vector3.zero : vertices[tip]);
            }
            var corners = new List<Vector3>(points);
            var triangles = new List<int>();
            for (int i = 2; i < corners.Count; i++)
            {
                triangles.Add(0);
                triangles.Add(i - 1);
                triangles.Add(i);
            }
            var hull = new Mesh { name = "Kaya gövdesi" };
            hull.SetVertices(corners);
            hull.SetTriangles(triangles, 0);
            return hull;
        }

        /// <summary>Arazideki işaret eskidi mi?</summary>
        public bool Moved => (Body.position - StampedAt).sqrMagnitude > voxel * voxel * 0.25f ||
                             Quaternion.Angle(Body.rotation, StampedRotation) > 3f;

        public void MarkStamped()
        {
            StampedAt = Body.position;
            StampedRotation = Body.rotation;
            StampedTime = Time.time;
        }

        /// <summary>Misafirde: kaya kendi fiziğiyle değil, ev sahibinden gelen yere göre durur.</summary>
        public void Follow(Vector3 position, Quaternion rotation)
        {
            if (!follows)
            {
                follows = true;
                Body.interpolation = RigidbodyInterpolation.None;
                Body.isKinematic = true;
            }
            targetPosition = position;
            targetRotation = rotation;
        }

        void Update()
        {
            if (!follows) return;
            float blend = 1f - Mathf.Exp(-FollowSharpness * Time.deltaTime);
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, targetPosition, blend),
                Quaternion.Slerp(transform.rotation, targetRotation, blend));
        }

        void OnGroundChanged(Bounds area)
        {
            if (groundChanged) return;
            area.Expand(GroundReach * 2f);
            groundChanged = area.Intersects(Shape.bounds);
        }

        void FixedUpdate()
        {
            if (follows || terrain == null || terrain.World == null) return;
            var p = Body.position;
            // Altı kazılınca uyuyan kaya havada kalmasın. Boş yere uyandırmak pahalıdır: iri kayanın
            // zeminle bütün temasları baştan hesaplanır.
            wake += Time.fixedDeltaTime;
            if (groundChanged && wake > 0.5f && Mathf.Abs(Time.fixedTime - lastWake) >= WakeGap)
            {
                lastWake = Time.fixedTime;
                wake = 0;
                groundChanged = false;
                Body.WakeUp();
            }
            if (p.y < -5f)
            {
                Body.position = new Vector3(p.x, terrain.World.hill.peak + Radius, p.z);
                Body.linearVelocity = Vector3.zero;
            }
        }

        void OnCollisionEnter(Collision collision)
        {
            if (follows || collision.contactCount == 0) return;
            var contact = collision.GetContact(0);
            float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
            if (speed < LoudSpeed) return;
            Hit?.Invoke(contact.point, speed);
            if (speed >= BreakSpeed && Volume >= BreakVolume) ShatterPending = true;
        }

        void OnDestroy()
        {
            if (terrain != null)
            {
                terrain.GroundChanged -= OnGroundChanged;
                if (Shape != null) terrain.ReportGround(Shape.bounds);
            }
            if (mesh != null) Destroy(mesh);
            if (hull != null) Destroy(hull);
            if (Stamped.IsCreated) Stamped.Dispose();
            if (Planes.IsCreated) Planes.Dispose();
            Grid?.Dispose();
        }
    }
}
