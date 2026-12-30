using UnityEngine;

namespace BDY
{
    [CreateAssetMenu(menuName = "BDY/Oyun Ayarı")]
    public class GameConfig : ScriptableObject
    {
        [Header("Arazi")]
        public float voxelSize = 0.15f;
        public float[] voxelSizeOptions = { 0.10f, 0.15f, 0.25f };
        public float hillHeight = 30f;

        [Header("Malzemeler")]
        public MaterialDefinition sand;
        public MaterialDefinition rock;

        [Header("Aletler (1, 2, 3 tuşları)")]
        public ToolDefinition[] tools;

        [Header("Taşıma kapları (küçükten büyüğe)")]
        public ContainerDefinition[] containers;

        [Tooltip("Satış noktasının yanında duran el arabası")]
        public ContainerDefinition wheelbarrow;

        [Header("Geçici performans testi (K tuşu)")]
        public ToolDefinition doomShovelTest;

        [Header("Görseller")]
        public Material terrainMaterial;
        public Material groundMaterial;
        public Material dustMaterial;
        public Material debrisMaterial;
        public Material skinMaterial;
        public Material metalMaterial;
        public Material woodMaterial;
    }
}
