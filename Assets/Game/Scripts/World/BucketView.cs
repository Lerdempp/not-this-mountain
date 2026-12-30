using UnityEngine;

namespace BDY
{
    /// <summary>Yerdeki kova; içindeki kum doldukça yükselir.</summary>
    public class BucketView : MonoBehaviour
    {
        const float Size = 0.45f;

        GameAuthority authority;
        Transform body, load;

        public void Init(GameAuthority authority, GameConfig config, Material sand)
        {
            this.authority = authority;
            body = new GameObject("Kova").transform;
            body.SetParent(transform, false);
            SellPoint.Bucket(body, Size, config);
            load = SellPoint.Part(body, PrimitiveType.Cylinder, Vector3.zero, Vector3.one, sand, false);
        }

        void Update()
        {
            if (authority == null) return;
            body.gameObject.SetActive(authority.BucketOnGround);
            body.position = authority.BucketPosition;

            float fill = Mathf.Clamp01((float)(authority.Bucket.Total / authority.Bucket.Capacity));
            load.gameObject.SetActive(fill > 0);
            load.localScale = new Vector3(Size * 0.8f, 0.001f + Size * 0.45f * fill, Size * 0.8f);
            load.localPosition = new Vector3(0, Size * (0.06f + 0.45f * fill), 0);
        }
    }
}
