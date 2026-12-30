using UnityEngine;

namespace BDY
{
    public enum ContainerVisual { Bucket, Basket }

    /// <summary>Kazılan malzemenin taşındığı kap.</summary>
    [CreateAssetMenu(menuName = "BDY/Kap")]
    public class ContainerDefinition : ScriptableObject
    {
        public string displayName;
        public ContainerVisual visual;
        [Tooltip("m³")]
        public float capacity = 0.1f;
        [Tooltip("Elindeyken yürüme ve koşma hızı çarpanı")]
        public float moveFactor = 1f;
        [Tooltip("İki el de dolu: elindeyken kazılamaz")]
        public bool needsBothHands;
    }
}
