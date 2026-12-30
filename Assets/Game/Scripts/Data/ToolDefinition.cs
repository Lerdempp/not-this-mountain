using System;
using UnityEngine;

namespace BDY
{
    public enum ToolVisual { Hand, Spoon, Shovel, DoomShovel }

    [Serializable]
    public struct UpgradeLevels
    {
        [Range(0, 5)] public int width;
        [Range(0, 5)] public int speed;
        [Range(0, 5)] public int power;
        public static UpgradeLevels Max => new UpgradeLevels { width = 5, speed = 5, power = 5 };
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
