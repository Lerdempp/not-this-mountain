using System.Collections.Generic;

namespace BDY
{
    public enum UpgradeTrack { Width, Speed, Power }

    /// <summary>
    /// Ortak kasa, oyuncuların kişisel aletleri ile geliştirmeleri ve ortak taşıma kabı. Sahneden bağımsızdır.
    /// 0 numaralı alet (el) herkeste baştan vardır.
    /// </summary>
    public class Shop
    {
        readonly ToolDefinition[] tools;
        readonly HashSet<(int player, int tool)> owned = new HashSet<(int, int)>();
        readonly HashSet<(int player, int tool)> ordered = new HashSet<(int, int)>();
        readonly Dictionary<(int player, int tool), UpgradeLevels> levels = new Dictionary<(int, int), UpgradeLevels>();

        public double Money { get; private set; }
        /// <summary>Sahip olunan en büyük kap; -1 = henüz yok, yalnızca el.</summary>
        public int Container { get; private set; } = -1;
        /// <summary>Sipariş edilmiş en büyük kap.</summary>
        public int OrderedContainer { get; private set; } = -1;
        readonly ContainerDefinition[] containers;

        public Shop(ToolDefinition[] tools, ContainerDefinition[] containers)
        {
            this.tools = tools;
            this.containers = containers;
        }

        /// <summary>Kaplar sırayla alınır ve herkesin ortağıdır.</summary>
        public bool TryOrderContainer(int index)
        {
            if (index != OrderedContainer + 1 || index >= containers.Length || !Pay(containers[index].price)) return false;
            OrderedContainer = index;
            return true;
        }

        public void DeliverContainer(int index)
        {
            Container = System.Math.Max(Container, index);
            OrderedContainer = System.Math.Max(OrderedContainer, index);
        }

        bool Valid(int tool) => tool >= 0 && tool < tools.Length;
        public bool Owns(int player, int tool) => tool == 0 || owned.Contains((player, tool));
        /// <summary>Sipariş verilmiş (yolda, kutuda ya da elde).</summary>
        public bool Ordered(int player, int tool) => tool == 0 || ordered.Contains((player, tool));
        public UpgradeLevels Levels(int player, int tool) => levels.TryGetValue((player, tool), out var l) ? l : default;

        public void Earn(double amount) => Money += amount;

        bool Pay(double amount)
        {
            if (Money < amount) return false;
            Money -= amount;
            return true;
        }

        public bool TryOrder(int player, int tool)
        {
            if (!Valid(tool) || Ordered(player, tool) || !Pay(tools[tool].price)) return false;
            ordered.Add((player, tool));
            return true;
        }

        /// <summary>Patronun parasız yolladığı alet.</summary>
        public bool TryGift(int player, int tool) => Valid(tool) && !Ordered(player, tool) && ordered.Add((player, tool));

        public void Deliver(int player, int tool)
        {
            ordered.Add((player, tool));
            owned.Add((player, tool));
        }

        /// <summary>Sıradaki seviyenin fiyatı; son seviyedeyse -1.</summary>
        public int UpgradeCost(int player, int tool, UpgradeTrack track)
        {
            int level = Levels(player, tool).Get(track);
            return level >= ToolDefinition.MaxLevel ? -1 : tools[tool].UpgradeCost(level);
        }

        public bool TryUpgrade(int player, int tool, UpgradeTrack track)
        {
            if (!Valid(tool) || !Owns(player, tool)) return false;
            int cost = UpgradeCost(player, tool, track);
            if (cost < 0 || !Pay(cost)) return false;
            levels[(player, tool)] = Levels(player, tool).Raised(track);
            return true;
        }

        public void Reset()
        {
            Money = 0;
            Container = OrderedContainer = -1;
            owned.Clear();
            ordered.Clear();
            levels.Clear();
        }
    }
}
