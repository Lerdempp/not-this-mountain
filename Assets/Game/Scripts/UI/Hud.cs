using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BDY
{
    /// <summary>Prototip göstergesi: yüzde, alet, nişangâh ve (F1) ölçümler.</summary>
    public class Hud : MonoBehaviour
    {
        static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

        Game game;
        GUIStyle big, small;
        float smoothed = 1f / 60f;
        bool stats;
        InputAction toggle;
        // Ölçülen hız: kazma sürerken kaldırılan hacim / süre.
        float volume, time, lastHit = -10f, measured;
        int measuredTool = -1;
        string saleText;
        float saleUntil;
        string fullText;
        float fullUntil;
        string notice;
        float noticeUntil;

        static string Lira(double value) => value.ToString(value < 100 ? "0.#" : "#,0", Turkish) + " ₺";

        public void Init(Game game)
        {
            this.game = game;
            game.Authority.Dug += OnDug;
            game.Authority.Notice += text => { notice = text; noticeUntil = Time.time + 4f; };
            game.Authority.Refused += cargo => { fullText = cargo.Name + " doldu!"; fullUntil = Time.time + 0.6f; };
            game.Authority.Sold += value => { saleText = $"+{Lira(value)}"; saleUntil = Time.time + 2f; };
            toggle = new InputAction("Ölçümler", binding: "<Keyboard>/f1");
            toggle.Enable();
        }

        void OnDug(DigResult r)
        {
            if (r.request.playerId != 0) return;
            var authority = game.Authority;
            float interval = r.tool.Interval(authority.Levels(r.request.playerId, r.request.toolId));
            if (r.request.toolId != measuredTool || Time.time - lastHit > interval + 0.3f)
            {
                volume = 0;
                time = 0;
                measuredTool = r.request.toolId;
            }
            else
            {
                volume += r.volume;
                time += Time.time - lastHit;
                measured = volume / time;
            }
            lastHit = Time.time;
        }

        void Update()
        {
            smoothed = Mathf.Lerp(smoothed, Time.unscaledDeltaTime, 0.05f);
            if (toggle != null && toggle.WasPressedThisFrame()) stats = !stats;
        }

        void OnGUI()
        {
            if (game == null || game.Terrain.World == null) return;
            big ??= new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter };
            small ??= new GUIStyle(GUI.skin.label) { fontSize = 16, richText = true };

            var world = game.Terrain.World;
            // Göz kumun içindeyse perde: yeraltından dışarısı görünmez.
            var eye = game.Player.Eye.transform;
            if (world.Density(eye.position) >= 0.5f || world.Density(eye.position + eye.forward * 0.15f) >= 0.5f)
            {
                var previous = GUI.color;
                var sand = game.Config.sand.color * 0.22f;
                sand.a = 1f;
                GUI.color = sand;
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = previous;
            }
            double percent = world.RemovedPercent;
            string text = "Yok edilen: %" + percent.ToString(percent <= 0 ? "0" : percent < 0.01 ? "0.000000" : "0.0000", Turkish);
            if (!game.Catalog.Open) Shadowed(new Rect(0, 12, Screen.width, 50), text, big);

            GUI.Label(new Rect(Screen.width / 2f - 4, Screen.height / 2f - 12, 20, 20), "·", big.fontSize > 0 ? small : big);

            var tool = game.Authority.Tool(game.User.ToolId);
            string tools = "";
            for (int i = 0; i < game.Config.tools.Length; i++)
                if (game.Authority.Owns(0, i))
                tools += (i == game.User.ToolId ? $"<b>[{i + 1} {game.Config.tools[i].displayName}]</b>  " : $"{i + 1} {game.Config.tools[i].displayName}  ");
            if (game.User.ToolId == GameAuthority.DoomToolId) tools += $"<b>[{tool.displayName}]</b>";
            if (game.Authority.Mastered(0, game.User.ToolId)) tools += $"  ★ {tool.masteryName}";
            Shadowed(new Rect(16, Screen.height - 34, Screen.width, 30), tools, small);

            if (!game.Catalog.Open) Shadowed(new Rect(16, 12, 460, 220),
                "WASD yürü · Shift koş · Boşluk zıpla\nSol tık kaz · E al/sat · Q bırak · Tab katalog\n1-7 alet · Esc imleç ve ayarlar\n" +
                "K test küreği (geçici) · V voxel boyutu\nR her şeyi sıfırla · F1 ölçümler · F2 para · F3 tüm ustalıklar", small);

            if (Cursor.lockState != CursorLockMode.Locked && !game.Catalog.Open)
                Shadowed(new Rect(0, Screen.height / 2f + 30, Screen.width, 50), "Başlamak için tıkla", big);

            if (game.Catalog.Open) return;
            if (Time.time < noticeUntil) Shadowed(new Rect(0, 100, Screen.width, 50), notice, big);
            DrawCargo();

            if (!stats) return;
            var levels = game.Authority.Levels(0, game.User.ToolId);
            string info =
                $"FPS: {1f / smoothed:0}\nVoxel: {world.access.voxel * 100:0} cm\n" +
                $"Alet hedefi: {tool.Rate(levels).ToString("0.###", Turkish)} m³/sn\n" +
                $"Ölçülen: {measured.ToString("0.###", Turkish)} m³/sn\n" +
                $"Kazılan: {world.RemovedVolume.ToString("0.###", Turkish)} / {world.InitialVolume:0} m³\n" +
                $"Voxel belleği: {world.VoxelBytes / 1048576} MB\nÜçgen: {game.Terrain.Triangles / 1000} bin\nUyanık chunk: {world.AwakeChunks}";
            Shadowed(new Rect(Screen.width - 300, 12, 290, 220), info, small);
        }

        /// <summary>Kasa, doluluk çubuğu ve satış noktasıyla ilgili ipuçları.</summary>
        void DrawCargo()
        {
            var authority = game.Authority;
            bool doom = game.User.ToolId == GameAuthority.DoomToolId;
            var cargo = authority.Load(0, game.User.ToolId);
            float middle = Screen.width / 2f;

            Shadowed(new Rect(0, 52, Screen.width, 50), "Kasa: " + Lira(authority.Money), big);

            var bar = new Rect(middle - 150, Screen.height - 80, 300, 16);
            var color = GUI.color;
            GUI.color = new Color(0, 0, 0, 0.6f);
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = cargo.IsFull ? new Color(0.9f, 0.3f, 0.2f) : new Color(0.85f, 0.68f, 0.4f);
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01((float)(cargo.Total / cargo.Capacity)), bar.height), Texture2D.whiteTexture);
            GUI.color = color;

            string label = $"{cargo.Name}: {cargo.Total.ToString("0.00", Turkish)} / {cargo.Capacity.ToString("0.##", Turkish)} m³";
            Shadowed(new Rect(bar.x, bar.y - 24, 400, 24), label, small);
            float distance = Vector3.Distance(game.Player.transform.position, SellPoint.Position);
            Shadowed(new Rect(bar.x, bar.y + 20, 400, 24), $"Satış noktası: {distance:0} m", small);
            var bucket = authority.Bucket;
            string kind = authority.HasContainer ? bucket.Name : "";
            string held = $"{bucket.Total.ToString("0.00", Turkish)} / {bucket.Capacity.ToString("0.##", Turkish)} m³";
            if (authority.HasBucket(0)) Shadowed(new Rect(bar.x, bar.y - 46, 500, 24), "Elinde: " + kind + " " + held, small);
            if (authority.BucketOnGround)
            {

                float away = Vector3.Distance(game.Player.transform.position, authority.BucketPosition);
                Shadowed(new Rect(bar.x, bar.y - 46, 500, 24),
                    $"Yerde: {kind} {held} · {away:0} m", small);
            }

            string barrow = CarryText.Status(authority, game.Player.transform.position);
            if (barrow != null) Shadowed(new Rect(bar.x, bar.y - 68, 500, 24), barrow, small);

            string hint =
                authority.NearDelivery(0) == null && CarryText.Hint(authority) is string carryHint ? carryHint :
                authority.NearDelivery(0) != null ? "E: kutuyu aç" :
                authority.CanPour(0) ? "E: boşalt (" + kind + ")" :
                authority.NearBucket(0) ? "E: al (" + kind + ")" :
                authority.NearSell(0) && authority.SaleValue(0) > 0 ? "E: sat (" + Lira(authority.SaleValue(0)) + ")" :
                Time.time < fullUntil ? fullText :
                cargo.IsFull && !doom ? (authority.HasContainer ? "Doldu! Kaba boşalt" : "Doldu! Satış noktasına götür") :
                Time.time < saleUntil ? saleText : null;
            if (hint != null) Shadowed(new Rect(0, Screen.height / 2f + 80, Screen.width, 50), hint, big);
        }

        static void Shadowed(Rect rect, string text, GUIStyle style)
        {
            var color = style.normal.textColor;
            style.normal.textColor = new Color(0, 0, 0, 0.7f);
            GUI.Label(new Rect(rect.x + 2, rect.y + 2, rect.width, rect.height), text, style);
            style.normal.textColor = Color.white;
            GUI.Label(rect, text, style);
            style.normal.textColor = color;
        }
    }
}
