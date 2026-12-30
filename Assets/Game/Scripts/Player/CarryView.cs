using UnityEngine;
using UnityEngine.Rendering;

namespace BDY
{
    /// <summary>Aletin ucunda biriken yükü ve eldeyken kovayı gösterir.</summary>
    public class CarryView : MonoBehaviour
    {
        GameAuthority authority;
        ToolUser user;
        Transform bucket, bucketLoad, mound;
        Vector3 moundSize;
        GameConfig config;
        ContainerDefinition shown;

        public Material Sand { get; private set; }

        public void Init(PlayerController player, ToolUser user, GameAuthority authority, GameConfig config)
        {
            this.authority = authority;
            this.user = user;
            this.config = config;
            Sand = new Material(config.skinMaterial);
            Sand.SetColor("_BaseColor", config.sand.color);

            bucket = new GameObject("Eldeki kova").transform;
            bucket.SetParent(player.Eye.transform, false);
            bucket.localPosition = new Vector3(-0.3f, -0.3f, 0.55f);
        }

        void LateUpdate()
        {
            if (authority == null || user.Model == null) return;

            if (authority.Container != shown) Build(authority.Container);
            bucket.gameObject.SetActive(authority.HasBucket(0));
            float inBucket = authority.HasContainer ? Mathf.Clamp01((float)(authority.Bucket.Total / authority.Bucket.Capacity)) : 0f;
            if (bucketLoad != null)
            {
            bucketLoad.gameObject.SetActive(inBucket > 0);
            bucketLoad.localScale = new Vector3(SellPoint.Radius(0.18f, shown.visual) * 1.75f, 0.001f + 0.075f * inBucket, SellPoint.Radius(0.18f, shown.visual) * 1.75f);
            bucketLoad.localPosition = new Vector3(0, 0.008f + 0.075f * inBucket, 0);
            }

            if (user.ToolId == GameAuthority.DoomToolId) return;
            var load = authority.Load(0, user.ToolId);
            if (mound == null || mound.parent != user.Model) BuildMound();
            float fill = Mathf.Clamp01((float)(load.Total / load.Capacity));
            mound.gameObject.SetActive(fill > 0);
            mound.localScale = moundSize * Mathf.Pow(Mathf.Max(fill, 0.05f), 0.33f);
        }

        void Build(ContainerDefinition container)
        {
            shown = container;
            foreach (Transform child in bucket) Destroy(child.gameObject);
            bucketLoad = null;
            if (container == null) return;
            SellPoint.Bucket(bucket, 0.18f, config, container.visual);
            bucketLoad = SellPoint.Part(bucket, PrimitiveType.Cylinder, Vector3.zero, Vector3.one, Sand, false);
            foreach (var renderer in bucket.GetComponentsInChildren<MeshRenderer>())
                renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>Alet değişince model yeniden kurulur; yığın da aletin ucuna yeniden konur.</summary>
        void BuildMound()
        {
            var visual = authority.Tool(user.ToolId).visual;
            Vector3 position;
            (position, moundSize) =
                visual == ToolVisual.Hand ? (new Vector3(0, 0.045f, 0.03f), new Vector3(0.1f, 0.06f, 0.11f)) :
                visual == ToolVisual.Spoon ? (new Vector3(0, 0.014f, 0.14f), new Vector3(0.055f, 0.035f, 0.075f)) :
                (new Vector3(0, 0.025f, 0.42f), new Vector3(0.16f, 0.09f, 0.18f) * ToolUser.HeadSize(visual));
            mound = SellPoint.Part(user.Model, PrimitiveType.Sphere, position, moundSize, Sand, false);
            mound.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
