using System;
using System.Collections.Generic;
using UnityEngine;

namespace BDY
{
    /// <summary>Ustalık: bir aletin üç geliştirmesi de son seviyeye gelince açılır.</summary>
    public partial class GameAuthority
    {
        /// <summary>Oyuncu yerde mi? Zıplayıp saplama için.</summary>
        public Func<int, bool> PlayerGrounded;
        readonly HashSet<int> slammed = new HashSet<int>();

        public bool Mastered(int playerId, int toolId) =>
            toolId != DoomToolId && Owns(playerId, toolId) && Levels(playerId, toolId).Equals(UpgradeLevels.Max);

        /// <summary>İki vuruş arası süre; ustalık kısaltabilir.</summary>
        public float Interval(int playerId, int toolId)
        {
            return Interval(Tool(toolId), Levels(playerId, toolId), Mastered(playerId, toolId));
        }

        static float Interval(ToolDefinition tool, UpgradeLevels levels, bool mastered) =>
            tool.Interval(levels) * (mastered ? tool.masteryInterval : 1f);

        /// <summary>Zıplayıp saplama hazır mı: her zıplayışta bir kez.</summary>
        public bool CanSlam(int playerId, int toolId)
        {
            if (PlayerGrounded == null || PlayerGrounded(playerId))
            {
                slammed.Remove(playerId);
                return false;
            }
            return Tool(toolId).visual == ToolVisual.SteelShovel && Mastered(playerId, toolId) && !slammed.Contains(playerId);
        }

        /// <summary>Bu vuruşun hacim çarpanı.</summary>
        static float MasteryBoost(ToolDefinition tool, bool mastered, float charge, bool slam)
        {
            if (!mastered) return 1f;
            switch (tool.visual)
            {
                case ToolVisual.SteelShovel: return slam ? tool.masteryVolume : 1f;
                case ToolVisual.DoomShovel: return Mathf.Lerp(1f, tool.masteryVolume, Mathf.Clamp01(charge));
                default: return tool.masteryVolume;
            }
        }

        /// <summary>Dev kürek savurunca yerdeki taşları uçurur. Kum ve oyuncu fırlatma co-op ile gelecek.</summary>
        void Fling(int playerId, int toolId, Vector3 point, Vector3 direction)
        {
            if (Tool(toolId).visual != ToolVisual.GiantShovel || !Mastered(playerId, toolId)) return;
            foreach (var stone in Stones)
            {
                if (stone.Held || (stone.transform.position - point).sqrMagnitude > 36f) continue;
                stone.Drop(stone.transform.position + Vector3.up * 0.3f, direction * 6f + Vector3.up * 5f);
            }
        }

        /// <summary>Geçici test tuşu (F3): bütün aletler, hepsi ustalık seviyesinde.</summary>
        public void GiveTestMastery(int playerId)
        {
            GrantAll(playerId);
            for (int tool = 0; tool < config.tools.Length; tool++)
                foreach (UpgradeTrack track in Enum.GetValues(typeof(UpgradeTrack)))
                    while (shop.UpgradeCost(playerId, tool, track) is int cost && cost >= 0)
                    {
                        shop.Earn(cost);
                        if (!shop.TryUpgrade(playerId, tool, track)) break;
                    }
        }
    }
}
