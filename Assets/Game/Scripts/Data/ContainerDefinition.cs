using UnityEngine;

namespace BDY
{
    public enum ContainerVisual { Bucket, Basket }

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
    }
}
