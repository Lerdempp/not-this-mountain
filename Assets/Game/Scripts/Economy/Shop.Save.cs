using System.IO;

namespace BDY
{
    public partial class Shop
    {
        public void Write(BinaryWriter writer)
        {
            writer.Write(Money);
            writer.Write(Container);
            writer.Write(OrderedContainer);
            writer.Write(owned.Count);
            foreach (var (player, tool) in owned) { writer.Write(player); writer.Write(tool); }
            writer.Write(ordered.Count);
            foreach (var (player, tool) in ordered) { writer.Write(player); writer.Write(tool); }
            writer.Write(levels.Count);
            foreach (var pair in levels)
            {
                writer.Write(pair.Key.player);
                writer.Write(pair.Key.tool);
                writer.Write(pair.Value.width);
                writer.Write(pair.Value.speed);
                writer.Write(pair.Value.power);
            }
        }

        public void Read(BinaryReader reader)
        {
            Reset();
            Money = reader.ReadDouble();
            Container = reader.ReadInt32();
            OrderedContainer = reader.ReadInt32();
            for (int n = reader.ReadInt32(); n > 0; n--) owned.Add((reader.ReadInt32(), reader.ReadInt32()));
            for (int n = reader.ReadInt32(); n > 0; n--) ordered.Add((reader.ReadInt32(), reader.ReadInt32()));
            for (int n = reader.ReadInt32(); n > 0; n--)
                levels[(reader.ReadInt32(), reader.ReadInt32())] = new UpgradeLevels
                {
                    width = reader.ReadInt32(), speed = reader.ReadInt32(), power = reader.ReadInt32(),
                };
        }
    }
}
