using UnityEngine;
using UnityEngine.InputSystem;

namespace BDY
{
    /// <summary>Girdiyi kazma isteğine çevirir ve eldeki aleti gösterir. Araziye doğrudan dokunmaz.</summary>
    public class ToolUser : MonoBehaviour
    {
        public int ToolId { get; private set; }
        /// <summary>Ölçüm sırasında tuş basılıymış gibi davranır.</summary>
        public bool AutoDig;

        PlayerController player;
        GameAuthority authority;
        GameConfig config;
        InputAction dig, doom, use, put;
        InputAction[] select;
        Transform model;
        public Transform Model => model;
        float nextSwing, swing;
        int lastTool;

        public void Init(PlayerController player, GameAuthority authority, GameConfig config)
        {
            this.player = player;
            this.authority = authority;
            this.config = config;
            dig = new InputAction("Kaz", binding: "<Mouse>/leftButton");
            doom = new InputAction("Test küreği", binding: "<Keyboard>/k");
            use = new InputAction("Kullan", binding: "<Keyboard>/e");
            use.Enable();
            put = new InputAction("Kovayı koy", binding: "<Keyboard>/q");
            put.Enable();
            dig.Enable();
            doom.Enable();
            select = new InputAction[config.tools.Length];
            for (int i = 0; i < select.Length; i++)
            {
                select[i] = new InputAction("Alet " + (i + 1), binding: "<Keyboard>/" + (i + 1));
                select[i].Enable();
            }
            Equip(0);
        }

        public void Equip(int toolId)
        {
            if (toolId != GameAuthority.DoomToolId) lastTool = toolId;
            ToolId = toolId;
            if (model != null) Destroy(model.gameObject);
            model = BuildModel(authority.Tool(toolId).visual);
        }

        void Update()
        {
            if (authority == null) return;
            bool locked = player.InputEnabled && Cursor.lockState == CursorLockMode.Locked;
            if (locked)
            {
                for (int i = 0; i < select.Length; i++)
                    if (select[i].WasPressedThisFrame()) Equip(i);
                if (use.WasPressedThisFrame()) authority.Submit(new UseRequest { playerId = 0 });
                if (put.WasPressedThisFrame())
                    authority.Submit(new PutRequest { playerId = 0, position = player.transform.position + player.transform.forward });
                if (doom.WasPressedThisFrame()) Equip(ToolId == GameAuthority.DoomToolId ? lastTool : GameAuthority.DoomToolId);
            }

            var tool = authority.Tool(ToolId);
            var levels = authority.Levels(0, ToolId);
            bool busy = authority.Held(0)?.Definition.needsBothHands == true;
            model.gameObject.SetActive(!busy);
            if (!busy && (AutoDig || (locked && dig.IsPressed())) && Time.time >= nextSwing)
            {
                nextSwing = Mathf.Max(nextSwing, Time.time - 0.05f) + tool.Interval(levels);
                swing = 1f;
                var eye = player.Eye.transform;
                authority.Submit(new DigRequest { playerId = 0, toolId = ToolId, origin = eye.position, direction = eye.forward });
            }
            Animate(tool.Interval(levels));
        }

        void Animate(float interval)
        {
            swing = Mathf.MoveTowards(swing, 0, Time.deltaTime / (interval * 0.9f));
            float arc = Mathf.Sin(swing * Mathf.PI);
            model.localPosition = new Vector3(0.28f, -0.28f + arc * 0.05f, 0.5f + arc * 0.18f);
            model.localRotation = Quaternion.Euler(arc * 35f, -8f, 0);
        }

        Transform BuildModel(ToolVisual visual)
        {
            var root = new GameObject("Alet").transform;
            root.SetParent(player.Eye.transform, false);
            switch (visual)
            {
                case ToolVisual.Hand:
                    Part(root, PrimitiveType.Cube, new Vector3(0, 0, 0), new Vector3(0.11f, 0.05f, 0.13f), config.skinMaterial);
                    for (int i = 0; i < 4; i++)
                        Part(root, PrimitiveType.Cube, new Vector3(-0.042f + i * 0.028f, -0.012f, 0.1f), new Vector3(0.022f, 0.026f, 0.08f), config.skinMaterial);
                    Part(root, PrimitiveType.Cube, new Vector3(-0.075f, -0.01f, 0.02f), new Vector3(0.03f, 0.03f, 0.08f), config.skinMaterial);
                    Part(root, PrimitiveType.Cube, new Vector3(0.02f, -0.02f, -0.2f), new Vector3(0.09f, 0.07f, 0.28f), config.skinMaterial);
                    break;
                case ToolVisual.Spoon:
                    Part(root, PrimitiveType.Cube, new Vector3(0, 0, 0), new Vector3(0.018f, 0.008f, 0.22f), config.metalMaterial);
                    Part(root, PrimitiveType.Sphere, new Vector3(0, 0, 0.14f), new Vector3(0.065f, 0.02f, 0.09f), config.metalMaterial);
                    Part(root, PrimitiveType.Cube, new Vector3(0, -0.02f, -0.07f), new Vector3(0.08f, 0.05f, 0.08f), config.skinMaterial);
                    break;
                default:
                    var metal = config.metalMaterial;
                    float size = visual == ToolVisual.DoomShovel ? 2.6f : 1f;
                    Part(root, PrimitiveType.Cube, new Vector3(0, 0, 0.05f), new Vector3(0.035f, 0.035f, 0.55f), config.woodMaterial);
                    Part(root, PrimitiveType.Cube, new Vector3(0, -0.005f, 0.42f), new Vector3(0.17f, 0.018f, 0.2f) * size, metal);
                    Part(root, PrimitiveType.Cube, new Vector3(0, -0.02f, -0.1f), new Vector3(0.08f, 0.07f, 0.09f), config.skinMaterial);
                    break;
            }
            return root;
        }

        static void Part(Transform root, PrimitiveType type, Vector3 position, Vector3 scale, Material material)
        {
            var part = GameObject.CreatePrimitive(type);
            Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(root, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
