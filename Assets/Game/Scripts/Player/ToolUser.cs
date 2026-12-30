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
        float nextSwing, swing, charge;
        int lastTool;
        UpgradeLevels shown;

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
            authority.Dug += OnDug;
            Equip(0);
        }

        public void Equip(int toolId)
        {
            if (toolId != GameAuthority.DoomToolId) lastTool = toolId;
            ToolId = toolId;
            if (model != null) Destroy(model.gameObject);
            shown = authority.Levels(0, toolId);
            model = BuildModel(authority.Tool(toolId).visual, shown);
            charge = 0;
            var visual = authority.Tool(toolId).visual;
            if ((visual == ToolVisual.Hand || visual == ToolVisual.Spoon) && authority.Mastered(0, toolId))
            {
                // İki elle / çift kaşık: aynısından solda bir tane daha.
                var second = BuildModel(visual, shown);
                second.SetParent(model, false);
                second.localPosition = new Vector3(-0.56f, 0, 0);
            }
        }

        void Update()
        {
            if (authority == null) return;
            // Geliştirme alınınca ya da her şey sıfırlanınca eldeki alet yenilenir.
            if (!authority.Owns(0, ToolId)) Equip(0);
            else if (!authority.Levels(0, ToolId).Equals(shown)) Equip(ToolId);
            bool locked = player.InputEnabled && Cursor.lockState == CursorLockMode.Locked;
            if (locked)
            {
                for (int i = 0; i < select.Length; i++)
                    if (select[i].WasPressedThisFrame() && authority.Owns(0, i)) Equip(i);
                if (use.WasPressedThisFrame()) authority.Submit(new UseRequest { playerId = 0 });
                if (put.WasPressedThisFrame())
                    authority.Submit(new PutRequest { playerId = 0, position = player.transform.position + player.transform.forward });
                if (doom.WasPressedThisFrame()) Equip(ToolId == GameAuthority.DoomToolId ? lastTool : GameAuthority.DoomToolId);
            }

            var tool = authority.Tool(ToolId);
            var levels = authority.Levels(0, ToolId);
            bool busy = authority.HandsBusy(0);
            model.gameObject.SetActive(!busy);
            bool mastered = authority.Mastered(0, ToolId);
            bool held = !busy && (AutoDig || (locked && dig.IsPressed()));
            if (mastered && tool.visual == ToolVisual.DoomShovel && !AutoDig)
            {
                // Basılı tutunca dolar, bırakınca vurur.
                if (held) charge = Mathf.Min(1f, charge + Time.deltaTime / tool.chargeTime);
                else if (charge > 0 && !busy && Time.time >= nextSwing) Swing(charge);
                if (busy) charge = 0;
            }
            else if (held && (Time.time >= nextSwing || authority.CanSlam(0, ToolId))) Swing(0f);
            Animate(authority.Interval(0, ToolId));
        }

        void Swing(float power)
        {
            nextSwing = Mathf.Max(nextSwing, Time.time - 0.05f) + authority.Interval(0, ToolId);
            swing = 1f;
            charge = 0;
            var eye = player.Eye.transform;
            authority.Submit(new DigRequest { playerId = 0, toolId = ToolId, origin = eye.position, direction = eye.forward, charge = power });
        }

        /// <summary>Roketli kürek ustalığı: her vuruşta ileri atılır.</summary>
        void OnDug(DigResult r)
        {
            if (r.request.playerId != 0 || r.tool.visual != ToolVisual.RocketShovel || !authority.Mastered(0, r.request.toolId)) return;
            var forward = r.request.direction;
            forward.y = 0;
            player.Dash(forward.normalized * r.tool.dashSpeed);
        }

        void Animate(float interval)
        {
            swing = Mathf.MoveTowards(swing, 0, Time.deltaTime / (interval * 0.9f));
            float arc = Mathf.Sin(swing * Mathf.PI);
            model.localPosition = new Vector3(0.28f, -0.28f + arc * 0.05f + charge * 0.12f, 0.5f + arc * 0.18f - charge * 0.2f);
            model.localRotation = Quaternion.Euler(arc * 35f - charge * 50f, -8f, 0);
        }

        /// <summary>Genişlik başı büyütür, Hız sapa kırmızı bant ekler, Güç başı altın rengine döndürür.</summary>
        public Transform BuildModel(ToolVisual visual, UpgradeLevels levels, Transform parent = null)
        {
            var root = new GameObject("Alet").transform;
            root.SetParent(parent != null ? parent : player.Eye.transform, false);
            float wide = 1f + (visual == ToolVisual.DoomShovel ? 0.04f : 0.1f) * levels.width;
            float strength = levels.power / (float)ToolDefinition.MaxLevel;
            var skin = config.skinMaterial;
            var head = visual == ToolVisual.Hand
                ? Tinted(skin, Color.Lerp(skin.GetColor("_BaseColor"), new Color(0.25f, 0.13f, 0.07f), strength))
                : Tinted(config.metalMaterial, Color.Lerp(config.metalMaterial.GetColor("_BaseColor"), new Color(1f, 0.72f, 0.15f), strength));
            var band = Tinted(skin, new Color(0.85f, 0.1f, 0.08f));

            switch (visual)
            {
                case ToolVisual.Hand:
                    Part(root, PrimitiveType.Cube, Vector3.zero, new Vector3(0.11f * wide, 0.05f, 0.13f), head);
                    for (int i = 0; i < 4; i++)
                        Part(root, PrimitiveType.Cube, new Vector3((-0.042f + i * 0.028f) * wide, -0.012f, 0.1f), new Vector3(0.022f * wide, 0.026f, 0.08f), head);
                    Part(root, PrimitiveType.Cube, new Vector3(-0.075f * wide, -0.01f, 0.02f), new Vector3(0.03f, 0.03f, 0.08f), head);
                    Part(root, PrimitiveType.Cube, new Vector3(0.02f, -0.02f, -0.2f), new Vector3(0.09f, 0.07f, 0.28f), skin);
                    for (int i = 0; i < levels.speed; i++)
                        Part(root, PrimitiveType.Cube, new Vector3(0.02f, -0.02f, -0.09f - i * 0.028f), new Vector3(0.096f, 0.076f, 0.012f), band);
                    break;
                case ToolVisual.Spoon:
                    Part(root, PrimitiveType.Cube, Vector3.zero, new Vector3(0.018f, 0.008f, 0.22f), head);
                    Part(root, PrimitiveType.Sphere, new Vector3(0, 0, 0.14f), new Vector3(0.065f * wide, 0.02f, 0.09f * wide), head);
                    Part(root, PrimitiveType.Cube, new Vector3(0, -0.02f, -0.07f), new Vector3(0.08f, 0.05f, 0.08f), skin);
                    for (int i = 0; i < levels.speed; i++)
                        Part(root, PrimitiveType.Cube, new Vector3(0, 0, -0.01f + i * 0.02f), new Vector3(0.024f, 0.014f, 0.008f), band);
                    break;
                default:
                    float size = HeadSize(visual) * wide;
                    Part(root, PrimitiveType.Cube, new Vector3(0, 0, 0.05f), new Vector3(0.035f, 0.035f, 0.55f), config.woodMaterial);
                    Part(root, PrimitiveType.Cube, new Vector3(0, -0.005f, 0.42f), new Vector3(0.17f, 0.018f, 0.2f) * size, head);
                    Part(root, PrimitiveType.Cube, new Vector3(0, -0.02f, -0.1f), new Vector3(0.08f, 0.07f, 0.09f), skin);
                    for (int i = 0; i < levels.speed; i++)
                        Part(root, PrimitiveType.Cube, new Vector3(0, 0, 0.02f + i * 0.05f), new Vector3(0.042f, 0.042f, 0.018f), band);
                    if (visual == ToolVisual.RocketShovel)
                        for (int side = -1; side <= 1; side += 2)
                        {
                            var rocket = Part(root, PrimitiveType.Cylinder, new Vector3(side * 0.075f, 0.005f, 0.25f), new Vector3(0.045f, 0.09f, 0.045f), band);
                            rocket.localRotation = Quaternion.Euler(90f, 0, 0);
                        }
                    break;
            }
            return root;
        }

        readonly System.Collections.Generic.Dictionary<(Material, Color), Material> tints =
            new System.Collections.Generic.Dictionary<(Material, Color), Material>();

        Material Tinted(Material source, Color color)
        {
            if (!tints.TryGetValue((source, color), out var material))
            {
                tints[(source, color)] = material = new Material(source);
                material.SetColor("_BaseColor", color);
            }
            return material;
        }

        public static float HeadSize(ToolVisual visual) =>
            visual == ToolVisual.DoomShovel ? 2.6f : visual == ToolVisual.GiantShovel ? 1.9f :
            visual == ToolVisual.RocketShovel ? 1.4f : visual == ToolVisual.SteelShovel ? 1.2f : 1f;

        static Transform Part(Transform root, PrimitiveType type, Vector3 position, Vector3 scale, Material material)
        {
            var part = GameObject.CreatePrimitive(type);
            Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(root, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return part.transform;
        }
    }
}
