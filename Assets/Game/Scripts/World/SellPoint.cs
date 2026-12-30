using UnityEngine;

namespace BDY
{
    /// <summary>Tepenin dibindeki satış tezgâhı. Yalnızca görüntüdür.</summary>
    public class SellPoint : MonoBehaviour
    {
        public static readonly Vector3 Position = new Vector3(5f, 0f, 61f);
        /// <summary>El arabasının durduğu yer (kutular tezgâhın öbür yanına düşer).</summary>
        public static readonly Vector3 BarrowPosition = new Vector3(8.5f, 0f, 61.5f);

        public void Init(GameConfig config)
        {
            transform.position = Position;

            // Tezgâh, uzaktan görülsün diye direk ve bayrak.
            Part(transform, PrimitiveType.Cube, new Vector3(0, 0.5f, 0), new Vector3(2.4f, 1f, 1f), config.woodMaterial, true);
            Part(transform, PrimitiveType.Cube, new Vector3(0, 1.03f, 0), new Vector3(2.6f, 0.06f, 1.2f), config.metalMaterial, false);
            Part(transform, PrimitiveType.Cylinder, new Vector3(1.4f, 2.5f, 0), new Vector3(0.12f, 2.5f, 0.12f), config.woodMaterial, true);
            Part(transform, PrimitiveType.Cube, new Vector3(0.75f, 4.5f, 0), new Vector3(1.3f, 0.8f, 0.05f), config.skinMaterial, false);

        }


        /// <summary>Kabın yarıçapı; boy kovanın yüksekliğidir.</summary>
        public static float Radius(float size, ContainerVisual visual) => size * (visual == ContainerVisual.Basket ? 0.75f : 0.45f);

        /// <summary>Üstü açık kap: metal kova ya da daha geniş, tahta sepet.</summary>
        public static void Bucket(Transform root, float size, GameConfig config, ContainerVisual visual)
        {
            const int Sides = 10;
            float radius = Radius(size, visual);
            bool basket = visual == ContainerVisual.Basket;
            var material = basket ? config.woodMaterial : config.metalMaterial;
            Part(root, PrimitiveType.Cylinder, new Vector3(0, size * 0.03f, 0), new Vector3(radius * 2f, size * 0.03f, radius * 2f), material, false);
            for (int i = 0; i < Sides; i++)
            {
                float angle = i * 360f / Sides;
                var turn = Quaternion.Euler(0, angle, 0);
                var side = Part(root, PrimitiveType.Cube, turn * new Vector3(0, size * 0.5f, radius),
                    new Vector3(radius * (basket ? 0.5f : 0.66f), size, size * 0.04f), material, false);
                side.localRotation = turn;
                if (!basket) continue;
                var rim = Part(root, PrimitiveType.Cube, turn * new Vector3(0, size, radius),
                    new Vector3(radius * 0.66f, size * 0.1f, size * 0.1f), material, false);
                rim.localRotation = turn;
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
