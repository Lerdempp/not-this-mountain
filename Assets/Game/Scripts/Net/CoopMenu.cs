using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BDY
{
    /// <summary>Oda kurma ve katılma; ayarlarla birlikte Esc ekranında durur.</summary>
    public class CoopMenu : MonoBehaviour
    {
        const string Field = "odaKodu";

        Game game;
        string code = "";
        bool local;
        /// <summary>Kod yazılıyor: harfler oyunun tuşu sayılmasın (R her şeyi sıfırlar).</summary>
        public bool Typing { get; private set; }

        public void Init(Game game)
        {
            this.game = game;
            local = Application.isEditor || Debug.isDebugBuild || Array.IndexOf(Environment.GetCommandLineArgs(), "-yerel") >= 0;
        }

        static Rect Area => new Rect(Screen.width / 2f - 280, Screen.height / 2f - 150, 560, 128);

        public bool Hovered => game != null && game.Settings.Shown && Settings.MouseIn(Area);

        void Update()
        {
            if (!game.Settings.Shown) Typing = false;
        }

        void OnGUI()
        {
            if (game == null || !game.Settings.Shown) return;
            var net = game.Net;
            var area = Area;
            GUI.Box(area, "");
            GUI.Box(area, "");   // tek kutu fazla saydam
            GUILayout.BeginArea(new Rect(area.x + 12, area.y + 8, area.width - 24, area.height - 16));
            if (net.State == NetState.Offline) DrawOffline(net);
            else DrawRoom(net);
            GUILayout.EndArea();
            Typing = GUI.GetNameOfFocusedControl() == Field;
        }

        void DrawOffline(NetSession net)
        {
            GUILayout.Label("Birlikte oyna (Steam açık olmalı)");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Oda kur", GUILayout.Height(30), GUILayout.Width(150))) Act(net.HostSteam);
            GUILayout.Space(16);
            GUILayout.Label("Kod:", GUILayout.Width(34));
            GUI.SetNextControlName(Field);
            code = GUILayout.TextField(code, 12, GUILayout.Height(30), GUILayout.Width(110));
            if (GUILayout.Button("Katıl", GUILayout.Height(30))) Act(() => net.JoinSteam(code));
            if (local)
            {
                GUILayout.Space(16);
                if (GUILayout.Button("Yerel kur", GUILayout.Height(30))) Act(() => net.HostLocal());
                if (GUILayout.Button("Yerel katıl", GUILayout.Height(30))) Act(() => net.JoinLocal());
            }
            GUILayout.EndHorizontal();
            GUILayout.Label(net.Status);
        }

        void DrawRoom(NetSession net)
        {
            if (!net.InRoom) GUILayout.Label(net.Status);
            else
            {
                string names = "";
                foreach (var player in net.Players.Values) names += (names == "" ? "" : ", ") + player.name;
                GUILayout.Label(net.Code == "" ? "Yerel oda" : $"Oda kodu: {net.Code}");
                GUILayout.Label($"{net.Players.Count}/{NetSession.MaxPlayers}: {names}");
            }
            GUILayout.BeginHorizontal();
            if (net.Code != "" && GUILayout.Button("Kodu kopyala", GUILayout.Height(30))) GUIUtility.systemCopyBuffer = net.Code;
            if (GUILayout.Button(net.InRoom ? "Odadan çık" : "Vazgeç", GUILayout.Height(30))) Act(() => net.Leave());
            GUILayout.EndHorizontal();
        }

        static void Act(Action action)
        {
            GUI.FocusControl(null);
            action();
        }
    }
}
