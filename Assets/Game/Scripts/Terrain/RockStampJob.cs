using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace BDY
{
    /// <summary>
    /// Kaya objesinin çarpışma gövdesinin kapladığı boş voxelleri işaretler: kum oraya akmaz, üstüne
    /// yığılır. Gövdenin içine kum girerse kaya sürekli yukarı itilir. Dolu voxellere dokunmaz; kum ne
    /// silinir ne yaratılır.
    /// </summary>
    [BurstCompile]
    public unsafe struct RockStampJob : IJob
    {
        public VoxelAccess voxels;
        /// <summary>Dışbükey gövde: her yön (xyz) için en uç uzaklık (w), ağırlık merkezine göre.</summary>
        [ReadOnly] public NativeArray<float4> hull;
        public float3 position;   // ağırlık merkezinin dünyadaki yeri
        public quaternion inverse;
        public int3 min, max;
        public NativeList<int3> stamped;

        float inner;   // bu yarıçapın içi her yönde gövdenin içindedir

        public void Execute()
        {
            float margin = voxels.voxel * 0.5f;   // kum yüzeyi iki voxel arasında oluşur
            inner = float.MaxValue;
            for (int i = 0; i < hull.Length; i++) inner = math.min(inner, hull[i].w);
            inner = math.max(inner + margin, 0f);
            for (int y = min.y; y <= max.y; y++)
            for (int z = min.z; z <= max.z; z++)
            for (int x = min.x; x <= max.x; x++)
            {
                var g = new int3(x, y, z);
                var h = voxels.chunks[voxels.ChunkIndex(g >> 5)];
                if (h.state != ChunkState.Stored) continue;
                int at = VoxelAccess.Local(x & 31, y & 31, z & 31);
                if (h.fill[at] != 0 || !Inside(math.mul(inverse, voxels.Center(g) - position), margin)) continue;
                h.mat[at] = VoxelMaterial.Boulder;
                stamped.Add(g);
            }
        }

        bool Inside(float3 p, float margin)
        {
            if (math.lengthsq(p) <= inner * inner) return true;
            for (int i = 0; i < hull.Length; i++)
                if (math.dot(p, hull[i].xyz) > hull[i].w + margin) return false;
            return true;
        }
    }
}
