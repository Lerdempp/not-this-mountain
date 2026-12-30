using UnityEngine;

namespace BDY
{
    /// <summary>Tepenin dibindeki satış tezgâhı. Yalnızca görüntüdür.</summary>
    public class SellPoint : MonoBehaviour
    {
        public static readonly Vector3 Position = new Vector3(5f, 0f, 61f);

        /// <summary>Kapların tezgâhın yanındaki yerleri (kova, sepet, ...).</summary>
        public static Vector3 ParkPosition(int index) => new Vector3(1.5f - index * 1.8f, 0f, 60f);

        public void Init(GameConfig config)
        {
            transform.position = Position;

            // Tezgâh, uzaktan görülsün diye direk ve bayrak.
            Part(transform, PrimitiveType.Cube, new Vector3(0, 0.5f, 0), new Vector3(2.4f, 1f, 1f), config.woodMaterial, true);
            Part(transform, PrimitiveType.Cube, new Vector3(0, 1.03f, 0), new Vector3(2.6f, 0.06f, 1.2f), config.metalMaterial, false);
            Part(transform, PrimitiveType.Cylinder, new Vector3(1.4f, 2.5f, 0), new Vector3(0.12f, 2.5f, 0.12f), config.woodMaterial, true);
            Part(transform, PrimitiveType.Cube, new Vector3(0.75f, 4.5f, 0), new Vector3(1.3f, 0.8f, 0.05f), config.skinMaterial, false);

        }


        /// <summary>Üstü açık kova: taban ve çepeçevre tahtalar. Verilen boy yüksekliktir.</summary>
        public static void Bucket(Transform root, float size, GameConfig config)
        {
            const int Sides = 10;
            float radius = size * 0.45f;
            Part(root, PrimitiveType.Cylinder, new Vector3(0, size * 0.03f, 0), new Vector3(radius * 2f, size * 0.03f, radius * 2f), config.metalMaterial, false);
            for (int i = 0; i < Sides; i++)
            {
                float angle = i * 360f / Sides;
                var turn = Quaternion.Euler(0, angle, 0);
                var side = Part(root, PrimitiveType.Cube, turn * new Vector3(0, size * 0.5f, radius),
                    new Vector3(radius * 0.66f, size, size * 0.04f), config.metalMaterial, false);
                side.localRotation = turn;
            }
        }

        public static Transform Part(Transform root, PrimitiveType type, Vector3 position, Vector3 scale, Material material, bool solid)
        {
            var part = GameObject.CreatePrimitive(type);
            if (!solid) Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(root, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return part.transform;
        }
    }
}
