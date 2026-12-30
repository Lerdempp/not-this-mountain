using UnityEngine;

namespace BDY
{
    /// <summary>Yerdeki kova ya da sepet; içindeki kum doldukça yükselir.</summary>
    public class BucketView : MonoBehaviour
    {
        const float Size = 0.45f;

        GameAuthority authority;
        GameConfig config;
        Material sand;
        Transform body, load;
        ContainerDefinition shown;

        public void Init(GameAuthority authority, GameConfig config, Material sand)
        {
            this.authority = authority;
            this.config = config;
            this.sand = sand;
        }

        void Update()
        {
            if (authority == null) return;
            if (authority.Container != shown) Build(authority.Container);
            if (body == null) return;
            body.gameObject.SetActive(authority.BucketOnGround);
            body.position = authority.BucketPosition;

            float fill = Mathf.Clamp01((float)(authority.Bucket.Total / authority.Bucket.Capacity));
            float wide = SellPoint.Radius(Size, shown.visual) * 1.8f;
            load.gameObject.SetActive(fill > 0);
            load.localScale = new Vector3(wide, 0.001f + Size * 0.45f * fill, wide);
            load.localPosition = new Vector3(0, Size * (0.06f + 0.45f * fill), 0);
        }

        void Build(ContainerDefinition container)
        {
            shown = container;
            if (body != null) Destroy(body.gameObject);
            body = null;
            if (container == null) return;
            body = new GameObject(container.displayName).transform;
            body.SetParent(transform, false);
            SellPoint.Bucket(body, Size, config, container.visual);
            load = SellPoint.Part(body, PrimitiveType.Cylinder, Vector3.zero, Vector3.one, sand, false);
        }
    }
}
