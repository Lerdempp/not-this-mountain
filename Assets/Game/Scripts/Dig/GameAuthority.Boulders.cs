using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BDY
{
    /// <summary>Araziden kopan iri kayalar: oluşma, kazılma, kırılma ve arazide kapladıkları yer.</summary>
    public partial class GameAuthority
    {
        const float StampInterval = 0.1f;

        public readonly List<Boulder> Boulders = new List<Boulder>();
        /// <summary>Kaya sert çarptı: yeri ve hızı.</summary>
        public event Action<Vector3, float> RockHit;
        Material boulderMaterial;

        void InitBoulders()
        {
            terrain.RocksDetached += OnDetached;
            // Yuvarlanan kayanın çevresindeki chunk'ların collider'ı da güncel kalsın.
            terrain.AlsoNear = NearBoulder;
        }

        bool NearBoulder(Vector3 point)
        {
            foreach (var boulder in Boulders)
            {
                float range = boulder.Radius + 6f;
                if ((boulder.Body.position - point).sqrMagnitude < range * range) return true;
            }
            return false;
        }

        void OnDetached(List<DetachedRock> rocks)
        {
            var access = terrain.World.access;
            foreach (var rock in rocks)
            {
                var origin = (Vector3)(access.origin + (float3)rock.min * access.voxel);
                Stamp(AddBoulder(rock.grid, origin, Quaternion.identity));
            }
            if (rocks.Count > 0) Notice?.Invoke("Kaya yerinden koptu!");
        }

        public Boulder AddBoulder(RockGrid grid, Vector3 origin, Quaternion rotation)
        {
            if (boulderMaterial == null)
            {
                // Arazideki kayayla aynı görünür; deseni kayayla birlikte döner.
                boulderMaterial = new Material(config.terrainMaterial);
                boulderMaterial.SetFloat("_Local", 1f);
            }
            var boulder = Boulder.Create(grid, origin, rotation, terrain, boulderMaterial);
            boulder.Hit += (point, speed) => RockHit?.Invoke(point, speed);
            Boulders.Add(boulder);
            return boulder;
        }

        void Stamp(Boulder boulder)
        {
            var bounds = boulder.Bounds;
            terrain.World.Stamp(boulder.Planes, bounds.center, bounds.extents, boulder.Body.position, boulder.Body.rotation,
                boulder.Stamped);
            boulder.MarkStamped();
        }

        /// <summary>Misafirde: ev sahibinde kalmayan kaya.</summary>
        public void RemoveShown(Boulder boulder) => Remove(boulder);

        void Remove(Boulder boulder)
        {
            terrain.World.Unstamp(boulder.Stamped);
            Boulders.Remove(boulder);
            boulder.Shape.enabled = false;
            boulder.gameObject.SetActive(false);
            Object.Destroy(boulder.gameObject);
        }

        /// <summary>Kırılanlar ayrılır, yer değiştirenlerin arazideki işareti yenilenir.</summary>
        void UpdateBoulders()
        {
            for (int i = Boulders.Count - 1; i >= 0; i--)
            {
                var boulder = Boulders[i];
                if (boulder.ShatterPending)
                {
                    boulder.ShatterPending = false;
                    int pieces = boulder.Volume > 40f ? 3 : 2;
                    Split(boulder, boulder.Grid.Shatter(pieces, (uint)Time.frameCount));
                }
                else if (boulder.Moved && Time.time - boulder.StampedTime >= StampInterval) Stamp(boulder);
            }
        }

        /// <summary>Kayayı verilen parçalara ayırır; taş sayılmayacak kadar küçükler atlanır.</summary>
        void Split(Boulder whole, List<List<int>> parts)
        {
            var velocity = whole.Body.linearVelocity;
            var spin = whole.Body.angularVelocity;
            var origin = whole.Origin;
            var rotation = whole.Body.rotation;
            float voxel = terrain.World.access.voxel;
            var pieces = new List<Boulder>();
            foreach (var part in parts)
            {
                var grid = whole.Grid.Cut(part, out var offset);
                var piece = AddBoulder(grid, origin + rotation * (Vector3)((float3)offset * voxel), rotation);
                piece.Body.linearVelocity = velocity * 0.6f;
                piece.Body.angularVelocity = spin;
                pieces.Add(piece);
            }
            Remove(whole);
            foreach (var piece in pieces) Stamp(piece);
        }

        /// <summary>Nişan hattında, range içindeki ilk kaya.</summary>
        public Boulder AimedBoulder(Vector3 origin, Vector3 direction, float range, out Vector3 point)
        {
            Boulder aimed = null;
            point = default;
            var ray = new Ray(origin, direction);
            foreach (var boulder in Boulders)
            {
                if (!boulder.Shape.Raycast(ray, out var hit, range)) continue;
                range = hit.distance;
                point = hit.point;
                aimed = boulder;
            }
            return aimed;
        }

        /// <summary>Kayadan volume (m³) kadar koparır; koparılan hacmi döndürür.</summary>
        double ChipBoulder(Boulder boulder, Vector3 point, float volume)
        {
            var world = terrain.World;
            var grid = boulder.Grid;
            long smallest = (long)(VoxelWorld.SmallestBoulder / world.UnitVolume);
            long taken = grid.Chip(boulder.ToGrid(point), math.max(1L, (long)(volume / world.UnitVolume)));

            // Kalan kırıntılar da aynı vuruşta alınır; iri kalanlar ayrı kaya olur.
            var parts = grid.Parts();
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                long units = 0;
                foreach (int cell in parts[i]) units += grid.fill[cell];
                if (units >= smallest) continue;
                foreach (int cell in parts[i]) grid.fill[cell] = 0;
                taken += units;
                parts.RemoveAt(i);
            }
            world.RemoveDetached(taken);

            if (parts.Count == 0) Remove(boulder);
            else if (parts.Count == 1)
            {
                boulder.Rebuild();
                Stamp(boulder);
            }
            else Split(boulder, parts);
            return taken * world.UnitVolume;
        }

        /// <summary>Arazi yenilenirken: işaretler eski araziyle birlikte gitti.</summary>
        void ResetBoulders()
        {
            foreach (var boulder in Boulders)
            {
                boulder.gameObject.SetActive(false);
                Object.Destroy(boulder.gameObject);
            }
            Boulders.Clear();
        }

        void WriteBoulders(BinaryWriter writer)
        {
            writer.Write(Boulders.Count);
            foreach (var boulder in Boulders)
            {
                var size = boulder.Grid.size;
                writer.Write(size.x);
                writer.Write(size.y);
                writer.Write(size.z);
                writer.Write(boulder.Grid.fill.ToArray());
                Write(writer, boulder.Origin);
                var r = boulder.Body.rotation;
                writer.Write(r.x);
                writer.Write(r.y);
                writer.Write(r.z);
                writer.Write(r.w);
            }
        }

        void ReadBoulders(BinaryReader reader)
        {
            for (int n = reader.ReadInt32(); n > 0; n--)
            {
                var size = new int3(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
                var bytes = reader.ReadBytes(size.x * size.y * size.z);
                if (bytes.Length != size.x * size.y * size.z) throw new EndOfStreamException("Kayıt yarım");
                var grid = new RockGrid(size);
                grid.fill.CopyFrom(bytes);
                var origin = ReadVector(reader);
                var rotation = new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                terrain.World.AddDetached(grid.Units());
                Stamp(AddBoulder(grid, origin, rotation));
            }
        }
    }
}
