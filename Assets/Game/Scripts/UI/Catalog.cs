using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BDY
{
    public enum CatalogPage { Closed, Digging, Carrying }

    /// <summary>
    /// Şirket kataloğu (Tab): kazma ve taşıma ayrı sekmelerdedir. Yalnızca istek gönderir.
    /// </summary>
    public class Catalog : MonoBehaviour
    {
        static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
        static readonly string[] Tracks = { "Genişlik", "Hız", "Güç" };
        const float Width = 700f, Row = 92f;

        Game game;
        InputAction toggle, close;
        /// <summary>Katalog açılınca son bakılan sekme gelir.</summary>
        CatalogPage last = CatalogPage.Digging;
        Vector2 scroll;
        public CatalogPage Page { get; private set; }
        public bool Open => Page != CatalogPage.Closed;

        public void Init(Game game)
        {
            this.game = game;
            toggle = new InputAction("Katalog", binding: "<Keyboard>/tab");
            close = new InputAction("Kapat", binding: "<Keyboard>/escape");
            toggle.Enable();
            close.Enable();
        }

        public void Show(CatalogPage page)
        {
            Page = page;
            if (Open) last = page;
            Cursor.lockState = Open ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = Open;
        }

        void Update()
        {
            if (game == null || !game.Player.InputEnabled) return;
            if (toggle.WasPressedThisFrame()) Show(Open ? CatalogPage.Closed : last);
            else if (Open && close.WasPressedThisFrame()) Page = CatalogPage.Closed;
        }


        static string Lira(double value) => value.ToString("#,0", Turkish) + " ₺";
        static string Volume(double value) => value.ToString("0.##", Turkish) + " m³";

        void OnGUI()
        {
            if (!Open) return;
            bool digging = Page == CatalogPage.Digging;
            // İki sekmede de pencere aynı boyda kalsın.
            int rows = Mathf.Max(game.Config.tools.Length, game.Authority.CarryChain.Count + 1);
            float height = Mathf.Min(130f + rows * Row, Screen.height - 40f);
            var area = new Rect((Screen.width - Width) / 2f, (Screen.height - height) / 2f, Width, height);

            GUI.depth = -1;
            GUI.Box(area, "");
            GUI.Box(area, "");   // tek kutu fazla saydam
            GUILayout.BeginArea(new Rect(area.x + 16, area.y + 10, area.width - 32, area.height - 20));
            GUILayout.Label($"ŞİRKET KATALOĞU — Kasa: {Lira(game.Authority.Money)}   (Tab ile kapat)");
            int tab = GUILayout.Toolbar(digging ? 0 : 1, new[] { "Kazma", "Taşıma" }, GUILayout.Height(34));
            if (tab != (digging ? 0 : 1)) Page = last = tab == 0 ? CatalogPage.Digging : CatalogPage.Carrying;
            scroll = GUILayout.BeginScrollView(scroll);
            if (digging) DrawTools();
            else DrawContainers();
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void DrawTools()
        {
            var authority = game.Authority;
            var tools = game.Config.tools;
            for (int i = 0; i < tools.Length; i++)
            {
                GUILayout.Space(8);
                var tool = tools[i];
                if (authority.Owns(0, i))
                {
                    var levels = authority.Levels(0, i);
                    GUILayout.Label($"{tool.displayName} — {tool.Rate(levels).ToString("0.###", Turkish)} m³/sn, taşıma {Volume(tool.Carry(levels))}");
                    GUILayout.Label($"Güç: kayada hız kumdakinin %{Mathf.RoundToInt(tool.RockFactor(levels) * 100)}" +
                                    (levels.power < ToolDefinition.MaxLevel ? $" → sonraki %{Mathf.RoundToInt(tool.RockFactor(levels.Raised(UpgradeTrack.Power)) * 100)}" : ""));
                    GUILayout.BeginHorizontal();
                    for (int t = 0; t < Tracks.Length; t++)
                    {
                        var track = (UpgradeTrack)t;
                        int cost = authority.UpgradeCost(0, i, track);
                        GUI.enabled = cost >= 0 && authority.Money >= cost;
                        string price = cost < 0 ? "tamam" : Lira(cost);
                        if (GUILayout.Button($"{Tracks[t]} {levels.Get(track)}/{ToolDefinition.MaxLevel}\n{price}", GUILayout.Height(44)))
                            authority.Submit(new UpgradeRequest { playerId = 0, toolId = i, track = track });
                        GUI.enabled = true;
                    }
                    GUILayout.EndHorizontal();
                    GUILayout.Label(authority.Mastered(0, i) ? $"★ Ustalık: {tool.masteryName} (açık)" : $"Ustalık: {tool.masteryName} (üçü de 5 olunca)");
                    continue;
                }

                GUILayout.Label(tool.displayName);
                bool waiting = authority.Ordered(0, i);
                bool gift = tool.price <= 0;
                GUI.enabled = !waiting && !gift && authority.Money >= tool.price;
                string label = waiting ? "Kutu satış noktasının yanında" : gift ? "Patron ilk satıştan sonra yollayacak" : $"Sipariş et — {Lira(tool.price)}";
                if (GUILayout.Button(label, GUILayout.Height(44)))
                    authority.Submit(new BuyRequest { playerId = 0, toolId = i });
                GUI.enabled = true;
            }
        }

        void DrawContainers()
        {
            var authority = game.Authority;
            var containers = authority.CarryChain;
            GUILayout.Space(8);
            GUILayout.Label("El — aletin üstünde ne sığarsa");
            GUILayout.Button("Baştan sende", GUILayout.Height(44));
            for (int i = 0; i < containers.Count; i++)
            {
                GUILayout.Space(8);
                var container = containers[i];
                GUILayout.Label($"{container.displayName} — {Volume(container.capacity)} (takımın ortak malı)");
                bool owned = authority.ContainerOwned(i);
                bool waiting = authority.ContainerOrdered(i);
                bool locked = i > 0 && !authority.ContainerOwned(i - 1);
                GUI.enabled = !owned && !waiting && !locked && authority.Money >= container.price;
                string label = owned ? "Takımda var" : waiting ? "Kutu satış noktasının yanında" :
                    locked ? $"Önce {containers[i - 1].displayName} al ({Lira(container.price)})" : $"Sipariş et — {Lira(container.price)}";
                if (GUILayout.Button(label, GUILayout.Height(44)))
                    authority.Submit(new BuyContainerRequest { playerId = 0, containerId = i });
                GUI.enabled = true;
            }
        }
    }
}
