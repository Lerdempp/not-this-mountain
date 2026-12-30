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

        public void Init(Game game)
        {
            this.game = game;
            game.Authority.Dug += OnDug;
            toggle = new InputAction("Ölçümler", binding: "<Keyboard>/f1");
            toggle.Enable();
        }

        void OnDug(DigResult r)
        {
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
            double percent = world.RemovedPercent;
            string text = "Yok edilen: %" + percent.ToString(percent <= 0 ? "0" : percent < 0.01 ? "0.000000" : "0.0000", Turkish);
            Shadowed(new Rect(0, 12, Screen.width, 50), text, big);

            GUI.Label(new Rect(Screen.width / 2f - 4, Screen.height / 2f - 12, 20, 20), "·", big.fontSize > 0 ? small : big);

            var tool = game.Authority.Tool(game.User.ToolId);
            string tools = "";
            for (int i = 0; i < game.Config.tools.Length; i++)
                tools += (i == game.User.ToolId ? $"<b>[{i + 1} {game.Config.tools[i].displayName}]</b>  " : $"{i + 1} {game.Config.tools[i].displayName}  ");
            if (game.User.ToolId == DigAuthority.DoomToolId) tools += $"<b>[{tool.displayName}]</b>";
            Shadowed(new Rect(16, Screen.height - 34, Screen.width, 30), tools, small);

            Shadowed(new Rect(16, 12, 460, 200),
                "WASD yürü · Shift koş · Boşluk zıpla\nSol tık kaz · 1/2/3 alet · Esc imleç\n" +
                "K test küreği (geçici) · V voxel boyutu\nR tepeyi sıfırla · F1 ölçümler", small);

            if (Cursor.lockState != CursorLockMode.Locked)
                Shadowed(new Rect(0, Screen.height / 2f + 30, Screen.width, 50), "Başlamak için tıkla", big);

            if (!stats) return;
            var levels = game.Authority.Levels(0, game.User.ToolId);
            string info =
                $"FPS: {1f / smoothed:0}\nVoxel: {world.access.voxel * 100:0} cm\n" +
                $"Alet hedefi: {tool.Rate(levels).ToString("0.###", Turkish)} m³/sn\n" +
                $"Ölçülen: {measured.ToString("0.###", Turkish)} m³/sn\n" +
                $"Kazılan: {world.RemovedVolume.ToString("0.###", Turkish)} / {world.InitialVolume:0} m³\n" +
                $"Voxel belleği: {world.VoxelBytes / 1048576} MB\nÜçgen: {game.Terrain.Triangles / 1000} bin\nUyanık chunk: {world.active.Count}";
            Shadowed(new Rect(Screen.width - 300, 12, 290, 220), info, small);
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
