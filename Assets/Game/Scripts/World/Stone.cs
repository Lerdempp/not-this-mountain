using Unity.Mathematics;
using UnityEngine;

namespace BDY
{
    /// <summary>Kayadan kopan büyük taş: gerçek fizik objesi, elde taşınır.</summary>
    public class Stone : MonoBehaviour
    {
        /// <summary>m³ (yalnızca kaya).</summary>
        public float Volume { get; private set; }
        public float Radius { get; private set; }
        public int Holder { get; private set; } = -1;
        public bool Held => Holder >= 0;
        public Rigidbody Body { get; private set; }

        MeshCollider shape;
        Mesh mesh;
        VoxelTerrain terrain;
        float wake;

        public static Stone Create(float volume, Vector3 position, Vector3 velocity, VoxelTerrain terrain, Material material)
        {
            var stone = new GameObject("Taş").AddComponent<Stone>();
            stone.Volume = volume;
            stone.Radius = Mathf.Pow(volume * 3f / (4f * Mathf.PI), 1f / 3f);
            stone.terrain = terrain;
            stone.mesh = Lump(stone.Radius);
            stone.transform.SetPositionAndRotation(position, UnityEngine.Random.rotation);
            stone.gameObject.AddComponent<MeshFilter>().sharedMesh = stone.mesh;
            stone.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
            stone.shape = stone.gameObject.AddComponent<MeshCollider>();
            stone.shape.convex = true;
            stone.shape.sharedMesh = stone.mesh;
            stone.Body = stone.gameObject.AddComponent<Rigidbody>();
            stone.Body.mass = volume * 800f;
            stone.Body.angularDamping = 0.8f;
            stone.Body.interpolation = RigidbodyInterpolation.Interpolate;
            stone.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            stone.Body.linearVelocity = velocity;
            return stone;
        }

        public void Grab(int playerId)
        {
            Holder = playerId;
            Body.isKinematic = true;
            Body.interpolation = RigidbodyInterpolation.None;
            shape.enabled = false;
        }

        public void Drop(Vector3 position, Vector3 velocity)
        {
            Holder = -1;
            transform.position = Body.position = position;
            shape.enabled = true;
            Body.isKinematic = false;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.linearVelocity = velocity;
        }

        /// <summary>Eldeyken oyuncunun önünde durur.</summary>
        public void Follow(Vector3 position, float yaw) => transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));

        void FixedUpdate()
        {
            if (Held || terrain == null || terrain.World == null) return;
            var p = Body.position;
            // Altı kazılınca uyuyan taş havada kalmasın; üstüne kum akınca gömülmesin.
            if ((wake += Time.fixedDeltaTime) > 0.5f) { wake = 0; Body.WakeUp(); }
            if (p.y < -3f) { Body.position = new Vector3(p.x, terrain.World.hill.peak + 3f, p.z); Body.linearVelocity = Vector3.zero; }
            else if (terrain.World.Density((float3)p) >= 0.6f) { Body.position = p + Vector3.up * 0.05f; Body.linearVelocity = Vector3.zero; }
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
        }

        /// <summary>Köşeleri rastgele oynatılmış yirmi yüzlü; düz gölgeli.</summary>
        static Mesh Lump(float radius)
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var corners = new[]
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            for (int i = 0; i < corners.Length; i++)
                corners[i] = corners[i].normalized * (radius * UnityEngine.Random.Range(0.8f, 1.2f));
            int[] faces =
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
            };
            var vertices = new Vector3[faces.Length];
            var triangles = new int[faces.Length];
            for (int i = 0; i < faces.Length; i++)
            {
                vertices[i] = corners[faces[i]];
                triangles[i] = i;
            }
            var mesh = new Mesh { vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
