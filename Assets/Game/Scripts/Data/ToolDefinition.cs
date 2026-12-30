using System;
using UnityEngine;

namespace BDY
{
    public enum ToolVisual { Hand, Spoon, Shovel, DoomShovel, SteelShovel, GiantShovel, RocketShovel }

    [Serializable]
    public struct UpgradeLevels
    {
        [Range(0, 5)] public int width;
        [Range(0, 5)] public int speed;
        [Range(0, 5)] public int power;
        public static UpgradeLevels Max => new UpgradeLevels { width = 5, speed = 5, power = 5 };

        public int Get(UpgradeTrack track) => track == UpgradeTrack.Width ? width : track == UpgradeTrack.Speed ? speed : power;

        public UpgradeLevels Raised(UpgradeTrack track)
        {
            var next = this;
            if (track == UpgradeTrack.Width) next.width++;
            else if (track == UpgradeTrack.Speed) next.speed++;
            else next.power++;
            return next;
        }
    }

    /// <summary>
    /// Bir aletin tüm ayarları. Hız (m³/sn) = vuruş başı hacim / vuruş aralığı.
    /// Genişlik hacmi büyütür, Hız aralığı kısaltır; ikisi de 5 iken maxRate'e ulaşılır.
    /// Güç kayadaki yavaşlamayı azaltır.
    /// </summary>
    [CreateAssetMenu(menuName = "BDY/Alet")]
    public class ToolDefinition : ScriptableObject
    {
        public const int MaxLevel = 5;

        public string displayName;
        public ToolVisual visual;

        [Header("Kumda kişi başı hız (m³/sn)")]
        public float baseRate;
        public float maxRate;

        [Header("Vuruş aralığı (sn)")]
        public float baseInterval;
        public float maxInterval;

        [Header("Kayada hız çarpanı (1 = yavaşlama yok)")]
        public float baseRockFactor = 0.25f;
        public float maxRockFactor = 0.7f;

        [Header("Çukur şekli: sağ, yukarı, ileri oranları ve köşelilik (2 = yuvarlak)")]
        public Vector3 shapeAxes = Vector3.one;
        public float shapeExponent = 2f;

        public float range = 3f;

        [Header("Aletin üstünde taşınabilen en fazla yük (m³)")]
        public float carryCapacity = 0.1f;

        [Header("Fiyatlar (₺)")]
        public float price;
        [Tooltip("İlk geliştirme seviyesinin fiyatı; her seviye upgradeGrowth ile çarpılır")]
        public float upgradePrice = 10f;
        public float upgradeGrowth = 1.6f;

        public int UpgradeCost(int level) => Mathf.RoundToInt(upgradePrice * Mathf.Pow(upgradeGrowth, level));

        /// <summary>Genişlik çukurla birlikte taşıma sınırını da büyütür.</summary>
        public float Carry(UpgradeLevels l) => carryCapacity * VolumePerHit(l) / VolumePerHit(default);

        [Header("Ustalık (üç geliştirme de 5 iken)")]
        public string masteryName;
        [Tooltip("Vuruş aralığı çarpanı")] public float masteryInterval = 1f;
        [Tooltip("Büyük darbenin hacim çarpanı")] public float masteryVolume = 1f;
        [Tooltip("Şarjın dolma süresi (sn), Kıyamet")] public float chargeTime = 1.5f;
        [Tooltip("Atılma hızı (m/sn), roketli kürek")] public float dashSpeed = 6f;

        [Header("His")]
        public float shake = 0.3f;
        public float soundPitch = 1f;

        public float Interval(UpgradeLevels l) => Mathf.Lerp(baseInterval, maxInterval, l.speed / (float)MaxLevel);

        public float VolumePerHit(UpgradeLevels l)
        {
            float baseVolume = baseRate * baseInterval;
            float maxVolume = maxRate * maxInterval;
            return baseVolume * Mathf.Pow(maxVolume / baseVolume, l.width / (float)MaxLevel);
        }

        public float Rate(UpgradeLevels l) => VolumePerHit(l) / Interval(l);

        public float RockFactor(UpgradeLevels l) => Mathf.Lerp(baseRockFactor, maxRockFactor, l.power / (float)MaxLevel);
    }
}
