using UnityEngine;

namespace BDY
{
    [CreateAssetMenu(menuName = "BDY/Malzeme")]
    public class MaterialDefinition : ScriptableObject
    {
        public string displayName;
        public Color color = Color.gray;
        [Tooltip("Kayabilen malzeme için durulma açısı (derece)")]
        public float reposeAngle = 34f;
        [Tooltip("Satış fiyatı (₺ / m³)")]
        public float pricePerCubicMeter = 100f;
    }
}
