using System;
using System.Text;
using System.Threading.Tasks;
using Steamworks;
using Steamworks.Data;

namespace BDY
{
    /// <summary>
    /// Kodla bulunan Steam odası. Oda yalnız ev sahibinin Steam kimliğini duyurur; oyunun bağlantısı
    /// NetSession'dadır. Steam ancak birlikte oynamak istenince açılır.
    /// </summary>
    public static class SteamRoom
    {
        /// <summary>Valve'ın deneme oyunu (Spacewar). Steam sayfası açılınca kendi numaramız yazılacak.</summary>
        const uint AppId = 480;
        public const int CodeLength = 6;
        // Birbirine benzeyen harf ve rakamlar yok (0/O, 1/I).
        const string Letters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        // Deneme numarasını başka geliştiriciler de kullanır; odalarımız bu işaretle ayrılır.
        const string GameKey = "oyun", GameValue = "bu-dagda-yok", CodeKey = "kod", HostKey = "ev";

        static Lobby? lobby;

        public static string Name => SteamClient.IsValid ? SteamClient.Name : "Oyuncu";

        public static bool Open(out string error)
        {
            error = null;
            if (SteamClient.IsValid) return true;
            try
            {
                SteamClient.Init(AppId, false);
                return true;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("Steam açılamadı: " + e.Message);
                error = "Steam'e bağlanılamadı. Steam açık ve girişli mi?";
                return false;
            }
        }

        public static void Tick()
        {
            if (SteamClient.IsValid) SteamClient.RunCallbacks();
        }

        public static string Clean(string code)
        {
            var clean = new StringBuilder();
            // Türkçe klavyede küçük i büyüyünce İ olur; ToUpperInvariant I verir.
            foreach (char c in (code ?? "").ToUpperInvariant())
                if (Letters.IndexOf(c) >= 0) clean.Append(c);
            return clean.ToString();
        }

        public static string NewCode()
        {
            var bytes = Guid.NewGuid().ToByteArray();
            var code = new char[CodeLength];
            for (int i = 0; i < CodeLength; i++) code[i] = Letters[bytes[i] % Letters.Length];
            return new string(code);
        }

        /// <summary>Odayı kurar ve kodunu verir; kurulamazsa null.</summary>
        public static async Task<string> Create(int players)
        {
            Leave();
            var made = await SteamMatchmaking.CreateLobbyAsync(players);
            if (!made.HasValue) return null;
            var room = made.Value;
            string code = NewCode();
            room.SetData(GameKey, GameValue);
            room.SetData(CodeKey, code);
            // Odaya girmeyen, sahibini soramaz; kimlik bu yüzden odanın bilgisine yazılır.
            room.SetData(HostKey, SteamClient.SteamId.Value.ToString());
            room.SetPublic();
            room.SetJoinable(true);
            lobby = room;
            return code;
        }

        /// <summary>Kodun sahibinin Steam kimliği; oda yoksa 0.</summary>
        public static async Task<ulong> Find(string code)
        {
            var rooms = await SteamMatchmaking.LobbyList.FilterDistanceWorldwide()
                .WithKeyValue(GameKey, GameValue).WithKeyValue(CodeKey, code).RequestAsync();
            if (rooms == null) return 0;
            foreach (var room in rooms)
                if (ulong.TryParse(room.GetData(HostKey), out ulong host)) return host;
            return 0;
        }

        public static void Leave()
        {
            if (lobby.HasValue && SteamClient.IsValid) lobby.Value.Leave();
            lobby = null;
        }
    }
}
