using UnityEngine;

namespace BDY
{
    public enum ContainerVisual { Bucket, Basket, Wheelbarrow }

    /// <summary>Kazılan malzemenin taşındığı kap. GameConfig.containers sırasıyla satın alınır.</summary>
    [CreateAssetMenu(menuName = "BDY/Kap")]
    public class ContainerDefinition : ScriptableObject
    {
        public string displayName;
        public ContainerVisual visual;
        [Tooltip("m³")]
        public float capacity = 0.1f;
        [Tooltip("₺")]
        public float price = 30f;
        [Header("El arabası")]
        [Tooltip("İterken yürüme ve koşma hızı çarpanı")]
        public float moveFactor = 1f;
        [Tooltip("Dolu arabanın devrildiği yana yatış (derece)")]
        public float tipAngle = 22f;
    }
}
