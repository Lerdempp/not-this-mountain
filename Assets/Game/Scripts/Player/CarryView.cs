using UnityEngine;
using UnityEngine.Rendering;

namespace BDY
{
    /// <summary>Aletin ucunda biriken yükü gösterir.</summary>
    public class CarryView : MonoBehaviour
    {
        GameAuthority authority;
        ToolUser user;
        Transform mound;
        Vector3 moundSize;

        public Material Sand { get; private set; }

        public void Init(PlayerController player, ToolUser user, GameAuthority authority, GameConfig config)
        {
            this.authority = authority;
            this.user = user;
            Sand = new Material(config.skinMaterial);
            Sand.SetColor("_BaseColor", config.sand.color);

        }

        void LateUpdate()
        {
            if (authority == null || user.Model == null) return;

            if (user.ToolId == GameAuthority.DoomToolId) return;
            var load = authority.Load(0, user.ToolId);
            if (mound == null || mound.parent != user.Model) BuildMound();
            float fill = Mathf.Clamp01((float)(load.Total / load.Capacity));
            mound.gameObject.SetActive(fill > 0);
            mound.localScale = moundSize * Mathf.Pow(Mathf.Max(fill, 0.05f), 0.33f);
        }

        /// <summary>Alet değişince model yeniden kurulur; yığın da aletin ucuna yeniden konur.</summary>
        void BuildMound()
        {
            var visual = authority.Tool(user.ToolId).visual;
            Vector3 position;
            (position, moundSize) =
                visual == ToolVisual.Hand ? (new Vector3(0, 0.045f, 0.03f), new Vector3(0.1f, 0.06f, 0.11f)) :
                visual == ToolVisual.Spoon ? (new Vector3(0, 0.014f, 0.14f), new Vector3(0.055f, 0.035f, 0.075f)) :
                (new Vector3(0, 0.025f, 0.42f), new Vector3(0.16f, 0.09f, 0.18f));
            mound = SellPoint.Part(user.Model, PrimitiveType.Sphere, position, moundSize, Sand, false);
            mound.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
