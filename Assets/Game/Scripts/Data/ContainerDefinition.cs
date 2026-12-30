using UnityEngine;

namespace BDY
{
    public enum ContainerVisual { Bucket }

    /// <summary>Kazılan malzemenin taşındığı kap.</summary>
    [CreateAssetMenu(menuName = "BDY/Kap")]
    public class ContainerDefinition : ScriptableObject
    {
        public string displayName;
        public ContainerVisual visual;
        [Tooltip("m³")]
        public float capacity = 0.1f;
    }
}
