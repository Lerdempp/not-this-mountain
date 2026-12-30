using System.IO;
using UnityEngine;

namespace BDY
{
    /// <summary>Takımın durumu: kasa, aletler, kaplar, yükler ve dünyadaki eşyalar.</summary>
    public partial class GameAuthority
    {
        public void Write(BinaryWriter writer)
        {
            shop.Write(writer);

            writer.Write(loads.Count);
            foreach (var pair in loads) { writer.Write(pair.Key); Write(writer, pair.Value); }

            writer.Write(holder);
            Write(writer, BucketPosition);
            Write(writer, Bucket);
            writer.Write(Bucket.Capacity);
            writer.Write(Bucket.Name ?? "");

            writer.Write(Barrow != null);
            if (Barrow != null)
            {
                Write(writer, Barrow.transform.position);
                writer.Write(Barrow.transform.eulerAngles.y);
                Write(writer, Barrow.Cargo);
            }

            writer.Write(Heaps.Count);
            foreach (var heap in Heaps)
            {
                Write(writer, heap.position);
                writer.Write(heap.cargo.Capacity);
                Write(writer, heap.cargo);
            }

            writer.Write(Stones.Count);
            foreach (var stone in Stones)
            {
                writer.Write(stone.Volume);
                // Eldeki taş oyuncunun yanına konur.
                Write(writer, stone.Held ? PlayerPosition(stone.Holder) + Vector3.up * 1.2f : stone.transform.position);
            }

            writer.Write(Deliveries.Count);
            foreach (var box in Deliveries)
            {
                writer.Write(box.playerId);
                writer.Write(box.toolId);
                writer.Write(box.containerId);
                Write(writer, box.position);
            }

            WriteBoulders(writer);
        }

        public void Read(BinaryReader reader, int version)
        {
            Reset();
            shop.Read(reader);
            if (version == 1) reader.ReadDouble();   // eski satış toplamı

            for (int n = reader.ReadInt32(); n > 0; n--)
            {
                var load = new Cargo();
                int player = reader.ReadInt32();
                Read(reader, load);
                loads[player] = load;
            }

            holder = reader.ReadInt32();
            BucketPosition = ReadVector(reader);
            Read(reader, Bucket);
            Bucket.Capacity = reader.ReadDouble();
            Bucket.Name = reader.ReadString();

            if (reader.ReadBoolean())
            {
                var position = ReadVector(reader);
                AddBarrow(config.wheelbarrow, position, reader.ReadSingle());
                Read(reader, Barrow.Cargo);
            }

            for (int n = reader.ReadInt32(); n > 0; n--)
            {
                var heap = new Heap { position = ReadVector(reader) };
                heap.cargo.Capacity = reader.ReadDouble();
                Read(reader, heap.cargo);
                Heaps.Add(heap);
            }

            for (int n = reader.ReadInt32(); n > 0; n--)
            {
                float volume = reader.ReadSingle();
                SpawnStone(volume, ReadVector(reader), Vector3.zero);
            }

            for (int n = reader.ReadInt32(); n > 0; n--)
                Deliveries.Add(new Delivery
                {
                    playerId = reader.ReadInt32(),
                    toolId = reader.ReadInt32(),
                    containerId = reader.ReadInt32(),
                    position = ReadVector(reader),
                    landTime = Time.time,
                });

            if (version >= 4) ReadBoulders(reader);
        }

        static void Write(BinaryWriter writer, Cargo cargo)
        {
            writer.Write(cargo.Sand);
            writer.Write(cargo.Rock);
        }

        static void Read(BinaryReader reader, Cargo cargo) => cargo.Restore(reader.ReadDouble(), reader.ReadDouble());

        static void Write(BinaryWriter writer, Vector3 v)
        {
            writer.Write(v.x);
            writer.Write(v.y);
            writer.Write(v.z);
        }

        static Vector3 ReadVector(BinaryReader reader) =>
            new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
    }
}
