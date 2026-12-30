using System;
using System.Collections.Generic;
using System.IO;
using Netcode.Transports.Facepunch;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace BDY
{
    public enum NetState { Offline, Connecting, Host, Client }

    /// <summary>Oyuncunun diğerlerine gösterilen hâli.</summary>
    public struct PlayerPose
    {
        public Vector3 position;
        public float yaw, pitch;
        public int toolId;

        public bool Valid => float.IsFinite(position.x) && float.IsFinite(position.y) && float.IsFinite(position.z) &&
                             float.IsFinite(yaw) && float.IsFinite(pitch);
    }

    public class NetPlayer
    {
        public ulong id;
        public string name;
        public PlayerPose pose;
        /// <summary>İlk konumu geldi mi; gelmeden gösterilmez.</summary>
        public bool placed;
    }

    /// <summary>
    /// Oda ve bağlantı. Oyunun geri kalanını bilmez: oyuncu listesini tutar, konumları taşır.
    /// Oyuncular Steam üzerinden bağlanır; yerel bağlantı yalnız geliştirme ve testler içindir.
    /// </summary>
    public class NetSession : MonoBehaviour
    {
        public const int MaxPlayers = 4;
        /// <summary>Ağdan giden verinin biçimi değişince artırılır; eski sürüm odaya giremez.</summary>
        const int Protocol = 2;
        const int MaxName = 32;
        const float SendInterval = 1f / 20f, ConnectTimeout = 20f;
        const string PoseMessage = "bdy.konum", RosterMessage = "bdy.liste";

        public NetState State { get; private set; }
        public bool InRoom => State == NetState.Host || State == NetState.Client;
        /// <summary>Arkadaşlara verilecek kod; yerel odada boştur.</summary>
        public string Code { get; private set; } = "";
        /// <summary>Son olayın oyuncuya gösterilecek açıklaması.</summary>
        public string Status { get; private set; } = "";
        /// <summary>Aynı bilgisayardaki ikinci pencere: kayıt dosyası ev sahibiyle ortak, ona yazmamalı.</summary>
        public bool SharesDisk { get; private set; }
        public ulong LocalId => manager != null ? manager.LocalClientId : 0;
        /// <summary>Odadaki herkes, kendisi dahil.</summary>
        public readonly Dictionary<ulong, NetPlayer> Players = new Dictionary<ulong, NetPlayer>();
        /// <summary>Kendi konumumuz; gönderilmeden önce sorulur.</summary>
        public Func<PlayerPose> LocalPose;
        /// <summary>Testte farklı sürümü denemek için.</summary>
        public string Version;

        /// <summary>Ağ açıldı; mesajlar şimdi dinlenmeye başlanabilir.</summary>
        public event Action Opened;
        /// <summary>Ev sahibinde: misafir girdi ya da çıktı.</summary>
        public event Action<ulong> Joined, Left;

        NetworkManager manager;
        readonly Dictionary<ulong, string> names = new Dictionary<ulong, string>();
        readonly List<ulong> targets = new List<ulong>();
        string localName;
        float nextSend, deadline;
        bool closing;
        int attempt;

        void Awake() => Version = Application.version + "/" + Protocol;

        public async void HostSteam()
        {
            if (!Begin("Oda kuruluyor…")) return;
            int mine = attempt;
            if (!SteamRoom.Open(out string error)) { Fail(error); return; }
            string code = null;
            try { code = await SteamRoom.Create(MaxPlayers); }
            catch (Exception e) { Debug.LogWarning("Steam odası kurulamadı: " + e.Message); }
            if (this == null || mine != attempt) { SteamRoom.Leave(); return; }   // beklerken vazgeçildi
            if (code == null) { Fail("Steam odayı kuramadı. İnternetini kontrol et."); return; }
            if (Launch(CreateSteam(0), SteamRoom.Name, true)) Code = code;
        }

        public async void JoinSteam(string code)
        {
            code = SteamRoom.Clean(code);
            if (code.Length != SteamRoom.CodeLength) { Status = $"Kod {SteamRoom.CodeLength} harf olmalı."; return; }
            if (!Begin("Oda aranıyor…")) return;
            int mine = attempt;
            if (!SteamRoom.Open(out string error)) { Fail(error); return; }
            ulong host = 0;
            try { host = await SteamRoom.Find(code); }
            catch (Exception e) { Debug.LogWarning("Steam odası aranamadı: " + e.Message); }
            if (this == null || mine != attempt) return;
            if (host == 0) { Fail("Bu kodla oda bulunamadı."); return; }
            if (Launch(CreateSteam(host), SteamRoom.Name, false)) Code = code;
        }

        public void HostLocal(ushort port = 7777)
        {
            if (Begin("Oda kuruluyor…")) Launch(CreateLocal(port), "Ev sahibi", true);
        }

        public void JoinLocal(ushort port = 7777)
        {
            if (!Begin("Bağlanılıyor…")) return;
            SharesDisk = true;
            Launch(CreateLocal(port), "Misafir", false);
        }

        public void Leave(string reason = "Odadan çıktın.") => Close(reason);

        bool Begin(string status)
        {
            if (State != NetState.Offline || manager != null) return false;
            attempt++;
            State = NetState.Connecting;
            Status = status;
            deadline = Time.unscaledTime + ConnectTimeout;
            return true;
        }

        void Fail(string status)
        {
            State = NetState.Offline;
            Status = status;
            SteamRoom.Leave();
        }

        NetworkTransport CreateSteam(ulong host)
        {
            var transport = NewManager().AddComponent<FacepunchTransport>();
            transport.targetSteamId = host;
            return transport;
        }

        NetworkTransport CreateLocal(ushort port)
        {
            var transport = NewManager().AddComponent<UnityTransport>();
            transport.SetConnectionData("127.0.0.1", port);
            return transport;
        }

        GameObject NewManager()
        {
            var root = new GameObject("Ağ");
            manager = root.AddComponent<NetworkManager>();
            manager.LogLevel = LogLevel.Normal;
            return root;
        }

        bool Launch(NetworkTransport transport, string name, bool host)
        {
            localName = Trim(name);
            manager.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = transport,
                ConnectionApproval = true,
                // Sahnede ağ objesi yok; her makine dünyayı kendi kurar.
                EnableSceneManagement = false,
                ConnectionData = Hello(),
            };
            manager.ConnectionApprovalCallback = Approve;
            manager.OnClientConnectedCallback += OnConnected;
            manager.OnClientDisconnectCallback += OnDisconnected;
            manager.OnTransportFailure += OnTransportFailure;
            names.Clear();
            if (!(host ? manager.StartHost() : manager.StartClient()))
            {
                Close(host ? "Oda kurulamadı." : "Bağlantı başlatılamadı.");
                return false;
            }
            manager.CustomMessagingManager.RegisterNamedMessageHandler(PoseMessage, OnPose);
            manager.CustomMessagingManager.RegisterNamedMessageHandler(RosterMessage, OnRoster);
            Opened?.Invoke();
            if (!host) return true;
            State = NetState.Host;
            Status = "";
            SendRoster();
            return true;
        }

        byte[] Hello()
        {
            var data = new MemoryStream();
            using (var writer = new BinaryWriter(data))
            {
                writer.Write(Version);
                writer.Write(localName);
            }
            return data.ToArray();
        }

        /// <summary>Ev sahibi: sürümü uymayan ya da fazla olan oyuncu, nedeni söylenerek geri çevrilir.</summary>
        void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            string version = null, name = null;
            try
            {
                using var reader = new BinaryReader(new MemoryStream(request.Payload));
                version = reader.ReadString();
                name = reader.ReadString();
            }
            catch (Exception) { }   // bozuk istek: sürüm uymamış sayılır

            response.CreatePlayerObject = false;
            if (version != Version) response.Reason = $"Sürümler farklı (oda: {Version}, sen: {version ?? "?"}). İkiniz de aynı sürümü açın.";
            else if (names.Count >= MaxPlayers) response.Reason = $"Oda dolu ({MaxPlayers} kişi).";
            else
            {
                response.Approved = true;
                names[request.ClientNetworkId] = Trim(name);
            }
        }

        static string Trim(string name)
        {
            name = (name ?? "").Replace("\n", " ").Trim();
            if (name.Length > MaxName) name = name.Substring(0, MaxName);
            return name.Length > 0 ? name : "Oyuncu";
        }

        void OnConnected(ulong id)
        {
            if (manager == null) return;
            if (manager.IsServer)
            {
                if (State != NetState.Host || id == manager.LocalClientId) return;
                SendRoster();
                Joined?.Invoke(id);
                return;
            }
            State = NetState.Client;
            Status = "";
        }

        void OnDisconnected(ulong id)
        {
            if (manager == null || closing) return;
            if (manager.IsServer)
            {
                if (names.Remove(id) && State == NetState.Host) SendRoster();
                Left?.Invoke(id);
                return;
            }
            string reason = manager.DisconnectReason;
            Close(State == NetState.Client ? "Oda kapandı ya da bağlantı koptu." :
                string.IsNullOrEmpty(reason) ? "Bağlanılamadı." : reason);
        }

        void OnTransportFailure() => Close("Bağlantı koptu.");

        /// <summary>Ev sahibi her değişiklikte listenin tamamını yollar.</summary>
        void SendRoster()
        {
            using var writer = new FastBufferWriter(256, Allocator.Temp, 4096);
            writer.WriteValueSafe(names.Count);
            foreach (var pair in names)
            {
                writer.WriteValueSafe(pair.Key);
                writer.WriteValueSafe(pair.Value);
            }
            ApplyRoster(names);
            if (Others(manager.LocalClientId)) manager.CustomMessagingManager.SendNamedMessage(RosterMessage, targets, writer);
        }

        void OnRoster(ulong sender, FastBufferReader reader)
        {
            if (manager.IsServer || sender != NetworkManager.ServerClientId) return;
            reader.ReadValueSafe(out int count);
            var list = new Dictionary<ulong, string>();
            for (int i = 0; i < count && i < MaxPlayers; i++)
            {
                reader.ReadValueSafe(out ulong id);
                reader.ReadValueSafe(out string name);
                list[id] = name;
            }
            ApplyRoster(list);
        }

        void ApplyRoster(Dictionary<ulong, string> list)
        {
            foreach (ulong id in new List<ulong>(Players.Keys))
                if (!list.ContainsKey(id)) Players.Remove(id);
            foreach (var pair in list)
            {
                if (!Players.TryGetValue(pair.Key, out var player)) Players[pair.Key] = player = new NetPlayer { id = pair.Key };
                player.name = pair.Value;
            }
        }

        /// <summary>Ev sahibi ve except dışındaki onaylı oyuncular; hiç yoksa false.</summary>
        bool Others(ulong except)
        {
            targets.Clear();
            foreach (ulong id in manager.ConnectedClientsIds)
                if (id != except && id != manager.LocalClientId) targets.Add(id);
            return targets.Count > 0;
        }

        public void Listen(string message, CustomMessagingManager.HandleNamedMessageDelegate handler) =>
            manager.CustomMessagingManager.RegisterNamedMessageHandler(message, handler);

        public void Send(string message, ulong to, FastBufferWriter writer, NetworkDelivery delivery) =>
            manager.CustomMessagingManager.SendNamedMessage(message, to, writer, delivery);

        /// <summary>Ev sahibi: yetişemeyen misafiri çıkarır.</summary>
        public void Kick(ulong id, string reason) => manager.DisconnectClient(id, reason);

        void SendPose(ulong owner, PlayerPose pose)
        {
            using var writer = new FastBufferWriter(64, Allocator.Temp);
            writer.WriteValueSafe(owner);
            writer.WriteValueSafe(pose.position);
            writer.WriteValueSafe(pose.yaw);
            writer.WriteValueSafe(pose.pitch);
            writer.WriteValueSafe(pose.toolId);
            var messages = manager.CustomMessagingManager;
            if (!manager.IsServer) messages.SendNamedMessage(PoseMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.UnreliableSequenced);
            else if (Others(owner)) messages.SendNamedMessage(PoseMessage, targets, writer, NetworkDelivery.UnreliableSequenced);
        }

        void OnPose(ulong sender, FastBufferReader reader)
        {
            reader.ReadValueSafe(out ulong owner);
            var pose = new PlayerPose();
            reader.ReadValueSafe(out pose.position);
            reader.ReadValueSafe(out pose.yaw);
            reader.ReadValueSafe(out pose.pitch);
            reader.ReadValueSafe(out pose.toolId);
            if (manager.IsServer) owner = sender;   // kimse başkasının yerine konum yollayamaz
            else if (sender != NetworkManager.ServerClientId) return;
            if (!pose.Valid || !Players.TryGetValue(owner, out var player)) return;
            player.pose = pose;
            player.placed = true;
            if (manager.IsServer) SendPose(owner, pose);
        }

        void Update()
        {
            SteamRoom.Tick();
            if (closing)
            {
                if (manager != null && manager.ShutdownInProgress) return;
                if (manager != null) Destroy(manager.gameObject);
                manager = null;
                closing = false;
                return;
            }
            if (State == NetState.Connecting && Time.unscaledTime > deadline) Close("Bağlanılamadı: karşıdan yanıt gelmedi.");
            if (!InRoom || LocalPose == null || Time.unscaledTime < nextSend) return;
            nextSend = Time.unscaledTime + SendInterval;
            SendPose(manager.LocalClientId, LocalPose());
        }

        /// <summary>Netcode kendi olayının içinde yok edilemez; kapanınca bir sonraki karede silinir.</summary>
        void Close(string status)
        {
            attempt++;
            State = NetState.Offline;
            Status = status;
            Code = "";
            Players.Clear();
            names.Clear();
            SteamRoom.Leave();
            if (manager == null) return;
            closing = true;
            manager.Shutdown();
        }

        void OnDestroy()
        {
            attempt++;
            SteamRoom.Leave();
            if (manager != null) Destroy(manager.gameObject);
        }
    }
}
