using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BDY
{
    /// <summary>
    /// Oyuncunun bilgisayarına özel ayarlar; imleç serbestken (Esc) ekranda durur. Kayıt dosyasına
    /// değil PlayerPrefs'e yazılır: tepe sıfırlansa da kalır, co-op'ta herkesinki ayrıdır.
    /// </summary>
    public class Settings : MonoBehaviour
    {
        public const int Unlimited = -1;
        const int DefaultLimit = 144;
        const string LimitKey = "fpsSiniri";
        public static readonly int[] Limits = { 75, 90, 120, 144, 165, 240, Unlimited };
        static readonly string[] Labels = Array.ConvertAll(Limits, l => l == Unlimited ? "Sınırsız" : l.ToString());

        Game game;
        public int FrameLimit { get; private set; }

        public void Init(Game game)
        {
            this.game = game;
            int saved = PlayerPrefs.GetInt(LimitKey, DefaultLimit);
            Apply(Array.IndexOf(Limits, saved) >= 0 ? saved : DefaultLimit);
        }

        public void SetFrameLimit(int limit)
        {
            Apply(limit);
            PlayerPrefs.SetInt(LimitKey, limit);
            PlayerPrefs.Save();
        }

        void Apply(int limit)
        {
            FrameLimit = limit;
            // Dikey eşitleme açıkken Unity kare sınırını yok sayar.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = limit;
        }

        /// <summary>İmleç serbest, oyun arkada bekliyor.</summary>
        public bool Shown => game != null && game.Player.InputEnabled && !game.Catalog.Open && Cursor.lockState != CursorLockMode.Locked;

        static Rect Area => new Rect(Screen.width / 2f - 280, Screen.height / 2f + 140, 560, 76);

        /// <summary>İmleç ayarların üstünde: tıklama oyunu başlatmamalı.</summary>
        public bool Hovered => Shown && MouseIn(Area);

        public static bool MouseIn(Rect area)
        {
            if (Mouse.current == null) return false;
            var mouse = Mouse.current.position.ReadValue();
            return area.Contains(new Vector2(mouse.x, Screen.height - mouse.y));
        }

        void OnGUI()
        {
            if (!Shown) return;
            var area = Area;
            GUI.Box(area, "");
            GUI.Box(area, "");   // tek kutu fazla saydam
            GUILayout.BeginArea(new Rect(area.x + 12, area.y + 8, area.width - 24, area.height - 16));
            GUILayout.Label("FPS sınırı");
            int current = Array.IndexOf(Limits, FrameLimit);
            int chosen = GUILayout.Toolbar(current, Labels, GUILayout.Height(30));
            if (chosen != current) SetFrameLimit(Limits[chosen]);
            GUILayout.EndArea();
        }
    }
}
