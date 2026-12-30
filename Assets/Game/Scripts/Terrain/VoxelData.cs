using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace BDY
{
    public enum ChunkState : byte { Air, Solid, Stored }

    /// <summary>Tamamı boş ya da tamamı dolu chunk'lar bellek tutmaz.</summary>
    public unsafe struct ChunkHeader
    {
        [NativeDisableUnsafePtrRestriction] public byte* fill;
        [NativeDisableUnsafePtrRestriction] public byte* mat;
        public ChunkState state;
    }

    public unsafe struct VoxelAccess
    {
        public const int Size = 32;
        public const int Volume = Size * Size * Size;

        [ReadOnly] public NativeArray<ChunkHeader> chunks;
        public int3 dims;
        public float voxel;
        public float3 origin;

        public int3 VoxelDims => dims * Size;
        public int ChunkIndex(int3 c) => c.x + dims.x * (c.z + dims.z * c.y);
        public int3 ChunkCoord(int i) => new int3(i % dims.x, i / (dims.x * dims.z), i / dims.x % dims.z);
        public static int Local(int x, int y, int z) => x + Size * (z + Size * y);
        public float3 Center(int3 g) => origin + ((float3)g + 0.5f) * voxel;

        public bool Inside(int3 g) => math.all(g >= 0) && math.all(g < VoxelDims);

        /// <summary>Simülasyon için: zemin ve dünya sınırı duvar sayılır.</summary>
        public byte Read(int3 g)
        {
            if (!Inside(g)) return 255;
            var h = chunks[ChunkIndex(g >> 5)];
            if (h.state == ChunkState.Stored) return h.fill[Local(g.x & 31, g.y & 31, g.z & 31)];
            return h.state == ChunkState.Solid ? (byte)255 : (byte)0;
        }

        /// <summary>Mesh için: zemin dolu, dünya sınırının yanı ve üstü boş.</summary>
        public void ReadForMesh(int3 g, out byte fill, out byte mat)
        {
            mat = VoxelMaterial.Sand;
            if (g.y < 0) { fill = 255; return; }
            if (!Inside(g)) { fill = 0; return; }
            var h = chunks[ChunkIndex(g >> 5)];
            if (h.state == ChunkState.Stored)
            {
                int i = Local(g.x & 31, g.y & 31, g.z & 31);
                fill = h.fill[i];
                mat = h.mat[i];
                return;
            }
            fill = h.state == ChunkState.Solid ? (byte)255 : (byte)0;
        }
    }
}
