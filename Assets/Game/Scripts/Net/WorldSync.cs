using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Mathematics;
using Unity.Netcode;
using UnityEngine;
using Random = UnityEngine.Random;

namespace BDY
{
    /// <summary>
    /// Ortak tepe. Araziyi, kumu ve kayaları yalnız ev sahibi hesaplar; misafir kazma isteğini yollar
    /// ve değişen yerleri sırayla kendi arazisine işler.
    /// </summary>
    public class WorldSync : MonoBehaviour
    {
        const string PieceMessage = "bdy.arazi", AckMessage = "bdy.alindi", DigMessage = "bdy.kaz", DugMessage = "bdy.vurus";
        const string BoulderMessage = "bdy.kaya", RockHitMessage = "bdy.carpma", FlowMessage = "bdy.akis";
        enum Packet : byte { World, Changes, Boulder, BoulderGone, BoulderRest }

        const float PackInterval = 0.05f, PoseInterval = 0.05f, AckInterval = 0.05f, FlowInterval = 0.07f;
        const long SlowBacklog = 64 * 1024;     // misafir bu kadar gerideyse değişiklikler biriktirilir
        // Ev internetinin yüklemesi dardır: akan kum bu bütçeye göre seyrelir (bayt/sn, bütün misafirler).
        const float FlowBudget = 500_000f, MostPerGuest = 250_000f, LongestFlowWait = 0.6f;
        const float StalledAfter = 2f;          // bu kadar süre yanıt vermeyen diğerlerini bekletmez (sn)
        const int MostWaiting = 2000;
        const float DigReach = 4f;              // isteğin oyuncunun bilinen yerine uzaklığı (m)
        const int FlowSamples = 12, BouldersPerMessage = 24;

        class Guest
        {
            public readonly PacketSender sender = new PacketSender();
            /// <summary>Tepenin tamamı kuyruğuna girdi; bundan sonraki değişiklikler de gider.</summary>
            public bool welcomed;
            public bool loading = true;
            public float heard;
        }

        class Shown
        {
            public int id, version;
            public Vector3 position;
            public Quaternion rotation;
            public float movedAt;
            public bool resting;
        }

        NetSession net;
        VoxelTerrain terrain;
        GameAuthority authority;
        Action<float> enter;
        Action exit;

        // Ev sahibi
        readonly Dictionary<ulong, Guest> guests = new Dictionary<ulong, Guest>();
        readonly Dictionary<Boulder, Shown> boulders = new Dictionary<Boulder, Shown>();
        readonly List<Boulder> gone = new List<Boulder>(), moving = new List<Boulder>();
        readonly List<ulong> late = new List<ulong>();
        VoxelWorld shared;
        int nextBoulder;
        float nextPack, nextPose, nextFlow, nextFall, flowSentAt;
        Task<byte[]> flowPacket;

        // Misafir
        PacketReceiver receiver;
        readonly Dictionary<int, (Boulder boulder, int version)> shown = new Dictionary<int, (Boulder, int)>();
        long acked;
        float nextAck;
        byte[] piece = new byte[PacketSender.Piece];

        /// <summary>Misafirde ev sahibinin tepesi geldi mi?</summary>
        public bool Ready { get; private set; }
        public float Progress => receiver?.Progress ?? 0f;
        /// <summary>Misafirlere gönderilen toplam arazi verisi (ölçüm için).</summary>
        public long SentBytes { get; private set; }

        /// <summary>enter: ev sahibinin voxel boyuyla boş tepe kurulur; exit: misafir kendi tepesine döner.</summary>
        public void Init(NetSession net, VoxelTerrain terrain, GameAuthority authority, Action<float> enter, Action exit)
        {
            this.net = net;
            this.terrain = terrain;
            this.authority = authority;
            this.enter = enter;
            this.exit = exit;
            net.Opened += OnOpened;
            net.Joined += id => guests[id] = new Guest { heard = Time.unscaledTime };
            net.Left += id => guests.Remove(id);
            // Yetkiliden sonra: bu karede kazılanlar da gönderilir. Bu anda mesh işi sürmez.
            terrain.Simulating += OnSimulating;
            terrain.FlowTicked += SendFlow;
            terrain.FallTicked += SendFall;
            authority.Dug += SendDug;
            authority.RockHit += SendRockHit;
        }

        bool Hosting => guests.Count > 0 && net.State == NetState.Host;

        void OnOpened()
        {
            net.Listen(PieceMessage, OnPiece);
            net.Listen(AckMessage, OnAck);
            net.Listen(DigMessage, OnDig);
            net.Listen(DugMessage, OnDug);
            net.Listen(BoulderMessage, OnBoulders);
            net.Listen(RockHitMessage, OnRockHit);
            net.Listen(FlowMessage, OnFlow);
        }

        void Update()
        {
            if (net.State == NetState.Client && receiver == null)
            {
                receiver = new PacketReceiver();
                acked = 0;
                authority.Forward = SendDig;
            }
            else if (net.State == NetState.Offline)
            {
                if (guests.Count > 0) guests.Clear();
                if (receiver == null) return;
                receiver = null;
                authority.Forward = null;
                shown.Clear();
                if (Ready) exit();
                Ready = false;
            }
        }

        void OnSimulating()
        {
            if (receiver != null) Receive();
            else if (Hosting) Share();
            else if (shared != null)
            {
                // Son misafir de çıktı: kopyalar bellekte durmasın.
                if (shared == terrain.World) shared.TrackChanges(false);
                shared = null;
                boulders.Clear();
            }
        }

        // ---- Ev sahibi ----

        void Share()
        {
            if (shared != terrain.World)
            {
                // İlk misafir geldi ya da tepe baştan kuruldu.
                shared = terrain.World;
                shared.TrackChanges(true);
                boulders.Clear();
                foreach (var guest in guests.Values)
                {
                    guest.sender.Drop();
                    guest.loading = true;
                    guest.welcomed = false;
                }
            }

            bool joining = false, slow = false;
            float now = Time.unscaledTime;
            foreach (var guest in guests.Values)
            {
                if (!guest.welcomed) joining = true;
                else if (!guest.loading && now - guest.heard < StalledAfter)
                    slow |= guest.sender.Waiting > 2 || guest.sender.Backlog > SlowBacklog;
            }

            // Süren kum adımı beklenmez; yarım adım da gönderilmez.
            if (now >= nextPack && !shared.SandRunning && (joining || !slow))
            {
                nextPack = now + PackInterval;
                SendChanges(joining || FlowDue(now));
                SendBoulders();
                if (joining) Welcome();
            }
            if (now >= nextPose)
            {
                nextPose = now + PoseInterval;
                SendPoses();
            }
            Pump();
        }

        /// <summary>Tepeyi almış olan herkese. Aynı paket hepsine gider, bir kez sıkıştırılır.</summary>
        Task<byte[]> Broadcast(Action<BinaryWriter> write)
        {
            Task<byte[]> packet = null;
            foreach (var guest in guests.Values)
                if (guest.welcomed) guest.sender.Add(packet ??= PacketSender.Pack(write));
            return packet;
        }

        /// <summary>Son kum paketinin boyuna göre sıradakinin zamanı.</summary>
        bool FlowDue(float now)
        {
            if (flowPacket == null) return true;
            if (!flowPacket.IsCompleted) return false;
            float rate = Mathf.Min(FlowBudget / guests.Count, MostPerGuest);
            return now - flowSentAt >= Mathf.Min(flowPacket.Result.Length / rate, LongestFlowWait);
        }

        void SendChanges(bool all)
        {
            if (all ? !shared.HasUnsent : !shared.HasUrgent) return;
            var changes = shared.PackUnsent(!all);
            var packet = Broadcast(writer =>
            {
                writer.Write((byte)Packet.Changes);
                writer.Write(changes);
            });
            if (!all) return;
            flowPacket = packet;
            flowSentAt = Time.unscaledTime;
        }

        void SendBoulders()
        {
            foreach (var pair in boulders)
                if (pair.Key == null || !authority.Boulders.Contains(pair.Key)) gone.Add(pair.Key);
            foreach (var boulder in gone)
            {
                int id = boulders[boulder].id;
                boulders.Remove(boulder);
                Broadcast(writer =>
                {
                    writer.Write((byte)Packet.BoulderGone);
                    writer.Write(id);
                });
            }
            gone.Clear();

            foreach (var boulder in authority.Boulders)
            {
                if (!boulders.TryGetValue(boulder, out var state)) boulders[boulder] = state = new Shown { id = nextBoulder++ };
                else if (state.version == boulder.Version) continue;
                state.version = boulder.Version;
                state.movedAt = Time.unscaledTime;
                Broadcast(WriteBoulder(boulder, state));
            }
        }

        static Action<BinaryWriter> WriteBoulder(Boulder boulder, Shown state)
        {
            int id = state.id, version = boulder.Version;
            var size = boulder.Grid.size;
            var fill = boulder.Grid.fill.ToArray();
            Vector3 origin = boulder.Origin, position = boulder.Body.position;
            var rotation = boulder.Body.rotation;
            return writer =>
            {
                writer.Write((byte)Packet.Boulder);
                writer.Write(id);
                writer.Write(version);
                writer.Write(size.x);
                writer.Write(size.y);
                writer.Write(size.z);
                Write(writer, origin);
                Write(writer, position);
                Write(writer, rotation);
                writer.Write(fill);
            };
        }

        /// <summary>Yeni gelen: tepenin ve kayaların tamamı. Hemen öncesinde herkes güncellenmiştir.</summary>
        void Welcome()
        {
            WorldSnapshot snapshot = null;
            float voxel = shared.access.voxel;
            foreach (var guest in guests.Values)
            {
                if (guest.welcomed) continue;
                guest.welcomed = true;
                snapshot ??= shared.Snapshot();
                var all = snapshot;
                guest.sender.Add(PacketSender.Pack(writer =>
                {
                    writer.Write((byte)Packet.World);
                    writer.Write(voxel);
                    VoxelWorld.WriteAll(writer, all);
                }));
                foreach (var pair in boulders) guest.sender.Add(PacketSender.Pack(WriteBoulder(pair.Key, pair.Value)));
            }
        }

        /// <summary>Yuvarlanan kayaların yeri sık ve kaybolabilir gider; durunca son yeri kesin gider.</summary>
        void SendPoses()
        {
            float now = Time.unscaledTime;
            foreach (var pair in boulders)
            {
                var body = pair.Key != null ? pair.Key.Body : null;
                var state = pair.Value;
                if (body == null) continue;
                if ((body.position - state.position).sqrMagnitude > 1e-5f || Quaternion.Angle(body.rotation, state.rotation) > 0.2f)
                {
                    state.position = body.position;
                    state.rotation = body.rotation;
                    state.movedAt = now;
                    state.resting = false;
                    moving.Add(pair.Key);
                }
                else if (!state.resting && now - state.movedAt > 0.3f)
                {
                    state.resting = true;
                    int id = state.id;
                    Vector3 position = state.position;
                    var rotation = state.rotation;
                    Broadcast(writer =>
                    {
                        writer.Write((byte)Packet.BoulderRest);
                        writer.Write(id);
                        Write(writer, position);
                        Write(writer, rotation);
                    });
                }
            }
            for (int start = 0; start < moving.Count; start += BouldersPerMessage)
            {
                int count = Mathf.Min(BouldersPerMessage, moving.Count - start);
                using var writer = new FastBufferWriter(1200, Allocator.Temp);
                writer.WriteValueSafe(count);
                for (int i = start; i < start + count; i++)
                {
                    var state = boulders[moving[i]];
                    writer.WriteValueSafe(state.id);
                    writer.WriteValueSafe(state.version);
                    writer.WriteValueSafe(state.position);
                    writer.WriteValueSafe(state.rotation);
                }
                SendAll(BoulderMessage, writer, NetworkDelivery.UnreliableSequenced);
            }
            moving.Clear();
        }

        void Pump()
        {
            foreach (var pair in guests)
            {
                var guest = pair.Value;
                while (guest.sender.Next(out var next))
                {
                    using var writer = new FastBufferWriter(next.Count + 8, Allocator.Temp);
                    writer.WriteValueSafe(next.Count);
                    writer.WriteBytesSafe(next.Array, next.Count, next.Offset);
                    net.Send(PieceMessage, pair.Key, writer, NetworkDelivery.ReliableFragmentedSequenced);
                    SentBytes += next.Count;
                }
                if (guest.welcomed && guest.sender.Empty) guest.loading = false;
                if (guest.sender.Waiting > MostWaiting) late.Add(pair.Key);
            }
            foreach (ulong id in late) net.Kick(id, "Bağlantın tepeye yetişemedi.");
            late.Clear();
        }

        void SendAll(string message, FastBufferWriter writer, NetworkDelivery delivery)
        {
            foreach (var pair in guests)
                if (!pair.Value.loading) net.Send(message, pair.Key, writer, delivery);
        }

        void OnAck(ulong sender, FastBufferReader reader)
        {
            if (!guests.TryGetValue(sender, out var guest)) return;
            reader.ReadValueSafe(out long received);
            guest.sender.Acknowledge(received);
            guest.heard = Time.unscaledTime;
        }

        void OnDig(ulong sender, FastBufferReader reader)
        {
            if (!guests.ContainsKey(sender)) return;
            var dig = new RemoteDig();
            reader.ReadValueSafe(out dig.request.toolId);
            reader.ReadValueSafe(out dig.request.origin);
            reader.ReadValueSafe(out dig.request.direction);
            reader.ReadValueSafe(out dig.request.charge);
            reader.ReadValueSafe(out dig.levels.width);
            reader.ReadValueSafe(out dig.levels.speed);
            reader.ReadValueSafe(out dig.levels.power);
            reader.ReadValueSafe(out dig.slam);
            reader.ReadValueSafe(out dig.room);
            dig.request.playerId = (int)sender;
            // Kazı oyuncunun bulunduğu yerden yapılır; bozuk sayı araziye ulaşmaz.
            if (!net.Players.TryGetValue(sender, out var player) || !player.placed) return;
            float away = (dig.request.origin - player.pose.position).sqrMagnitude, length = dig.request.direction.sqrMagnitude;
            if (!(away <= DigReach * DigReach) || !(length > 0.5f && length < 2f) || !float.IsFinite(dig.request.charge)) return;
            authority.Submit(dig);
        }

        void SendDug(DigResult result)
        {
            if (!Hosting) return;
            using var writer = new FastBufferWriter(64, Allocator.Temp);
            writer.WriteValueSafe(result.request.playerId);
            writer.WriteValueSafe(result.request.toolId);
            writer.WriteValueSafe(result.request.direction);
            writer.WriteValueSafe(result.point);
            writer.WriteValueSafe(result.volume);
            writer.WriteValueSafe(result.rockShare);
            SendAll(DugMessage, writer, NetworkDelivery.ReliableSequenced);
        }

        void SendRockHit(Vector3 point, float speed)
        {
            if (!Hosting) return;
            using var writer = new FastBufferWriter(32, Allocator.Temp);
            writer.WriteValueSafe(point);
            writer.WriteValueSafe(speed);
            SendAll(RockHitMessage, writer, NetworkDelivery.Unreliable);
        }

        /// <summary>Akan kumun tozu ve hışırtısı için birkaç örnek; miktar toplamı korunur.</summary>
        void SendFlow(List<float4> flow)
        {
            if (!Hosting || flow.Count == 0 || Time.unscaledTime < nextFlow) return;
            nextFlow = Time.unscaledTime + FlowInterval;
            float total = 0;
            foreach (var f in flow) total += f.w;
            int count = Mathf.Min(flow.Count, FlowSamples);
            using var writer = new FastBufferWriter(400, Allocator.Temp);
            writer.WriteValueSafe(false);
            writer.WriteValueSafe(count);
            for (int i = 0; i < count; i++)
            {
                Vector3 at = flow[Random.Range(0, flow.Count)].xyz;
                writer.WriteValueSafe(at);
                writer.WriteValueSafe(total / count);
                writer.WriteValueSafe(false);
            }
            SendAll(FlowMessage, writer, NetworkDelivery.Unreliable);
        }

        void SendFall(List<SandDrop> drops)
        {
            if (!Hosting || drops.Count == 0 || Time.unscaledTime < nextFall) return;
            nextFall = Time.unscaledTime + FlowInterval;
            int count = Mathf.Min(drops.Count, FlowSamples);
            using var writer = new FastBufferWriter(400, Allocator.Temp);
            writer.WriteValueSafe(true);
            writer.WriteValueSafe(count);
            for (int i = 0; i < count; i++)
            {
                var drop = drops[Random.Range(0, drops.Count)];
                writer.WriteValueSafe((Vector3)drop.from);
                writer.WriteValueSafe(drop.drop);
                writer.WriteValueSafe(drop.rubble);
            }
            SendAll(FlowMessage, writer, NetworkDelivery.Unreliable);
        }

        // ---- Misafir ----

        void Receive()
        {
            try
            {
                while (receiver.Next(out var data)) Apply(data);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Tepe verisi işlenemedi: " + e);
                net.Leave("Tepe verisi bozuldu, odadan çıkıldı.");
                return;
            }
            if (receiver.Received == acked || Time.unscaledTime < nextAck && receiver.Received - acked < 4 * PacketSender.Piece) return;
            nextAck = Time.unscaledTime + AckInterval;
            acked = receiver.Received;
            using var writer = new FastBufferWriter(8, Allocator.Temp);
            writer.WriteValueSafe(acked);
            net.Send(AckMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
        }

        void Apply(byte[] data)
        {
            using var reader = new BinaryReader(new MemoryStream(data));
            switch ((Packet)reader.ReadByte())
            {
                case Packet.World:
                    float voxel = reader.ReadSingle();
                    shown.Clear();
                    enter(voxel);
                    terrain.World.ApplyChanges(data, (int)reader.BaseStream.Position, true);
                    terrain.MeshEverything();
                    Ready = true;
                    break;
                case Packet.Changes:
                    terrain.World.ApplyChanges(data, 1, false);
                    break;
                case Packet.Boulder:
                    ReadBoulder(reader);
                    break;
                case Packet.BoulderGone:
                    Hide(reader.ReadInt32());
                    break;
                case Packet.BoulderRest:
                    int id = reader.ReadInt32();
                    var position = ReadVector(reader);
                    var rotation = ReadRotation(reader);
                    if (shown.TryGetValue(id, out var resting)) resting.boulder.Follow(position, rotation);
                    break;
                default:
                    throw new InvalidDataException("Bilinmeyen paket");
            }
        }

        void ReadBoulder(BinaryReader reader)
        {
            int id = reader.ReadInt32(), version = reader.ReadInt32();
            var size = new int3(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            Vector3 origin = ReadVector(reader), position = ReadVector(reader);
            var rotation = ReadRotation(reader);
            if (math.any(size <= 0) || math.any(size > 1024)) throw new InvalidDataException("Kaya boyu bozuk");
            var fill = reader.ReadBytes(size.x * size.y * size.z);
            if (fill.Length != size.x * size.y * size.z) throw new EndOfStreamException("Kaya yarım");
            var grid = new RockGrid(size);
            grid.fill.CopyFrom(fill);
            // Kazılan kaya yeni voxelleriyle baştan kurulur.
            Hide(id);
            var boulder = authority.AddBoulder(grid, origin, rotation);
            boulder.Follow(position, rotation);
            shown[id] = (boulder, version);
        }

        void Hide(int id)
        {
            if (!shown.TryGetValue(id, out var old)) return;
            shown.Remove(id);
            authority.RemoveShown(old.boulder);
        }

        void OnPiece(ulong sender, FastBufferReader reader)
        {
            if (net.State != NetState.Client || sender != NetworkManager.ServerClientId) return;
            if (receiver == null) Update();   // ilk parça, durum değişikliğiyle aynı karede gelebilir
            reader.ReadValueSafe(out int count);
            if (count <= 0 || count > piece.Length) return;
            reader.ReadBytesSafe(ref piece, count);
            receiver.Add(piece, count);
        }

        void SendDig(RemoteDig dig)
        {
            if (!Ready || net.State != NetState.Client) return;
            using var writer = new FastBufferWriter(96, Allocator.Temp);
            writer.WriteValueSafe(dig.request.toolId);
            writer.WriteValueSafe(dig.request.origin);
            writer.WriteValueSafe(dig.request.direction);
            writer.WriteValueSafe(dig.request.charge);
            writer.WriteValueSafe(dig.levels.width);
            writer.WriteValueSafe(dig.levels.speed);
            writer.WriteValueSafe(dig.levels.power);
            writer.WriteValueSafe(dig.slam);
            writer.WriteValueSafe(dig.room);
            net.Send(DigMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
        }

        bool FromHost(ulong sender) => Ready && net.State == NetState.Client && sender == NetworkManager.ServerClientId;

        void OnDug(ulong sender, FastBufferReader reader)
        {
            if (!FromHost(sender)) return;
            var result = new DigResult();
            reader.ReadValueSafe(out int player);
            reader.ReadValueSafe(out result.request.toolId);
            reader.ReadValueSafe(out result.request.direction);
            reader.ReadValueSafe(out result.point);
            reader.ReadValueSafe(out result.volume);
            reader.ReadValueSafe(out result.rockShare);
            result.tool = authority.Tool(result.request.toolId);
            if (result.tool == null) return;
            // Her makinede 0 kendi oyuncusudur; ev sahibinin 0'ı ile bizim numaramız yer değiştirir.
            int me = (int)net.LocalId;
            result.request.playerId = player == me ? 0 : player == 0 ? me : player;
            authority.Confirm(result);
        }

        void OnBoulders(ulong sender, FastBufferReader reader)
        {
            if (!FromHost(sender)) return;
            reader.ReadValueSafe(out int count);
            for (int i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out int id);
                reader.ReadValueSafe(out int version);
                reader.ReadValueSafe(out Vector3 position);
                reader.ReadValueSafe(out Quaternion rotation);
                // Ağırlık merkezi voxellerle değişir: başka sürümün yeri buna uymaz.
                if (shown.TryGetValue(id, out var rock) && rock.version == version) rock.boulder.Follow(position, rotation);
            }
        }

        void OnRockHit(ulong sender, FastBufferReader reader)
        {
            if (!FromHost(sender)) return;
            reader.ReadValueSafe(out Vector3 point);
            reader.ReadValueSafe(out float speed);
            authority.ShowRockHit(point, speed);
        }

        void OnFlow(ulong sender, FastBufferReader reader)
        {
            if (!FromHost(sender)) return;
            reader.ReadValueSafe(out bool fall);
            reader.ReadValueSafe(out int count);
            var flow = new List<float4>();
            var drops = new List<SandDrop>();
            for (int i = 0; i < count && i < FlowSamples; i++)
            {
                reader.ReadValueSafe(out Vector3 at);
                reader.ReadValueSafe(out float amount);
                reader.ReadValueSafe(out bool rubble);
                if (fall) drops.Add(new SandDrop { from = at, drop = amount, rubble = rubble });
                else flow.Add(new float4(at, amount));
            }
            if (fall) terrain.ShowFall(drops);
            else terrain.ShowFlow(flow);
        }

        static void Write(BinaryWriter writer, Vector3 v)
        {
            writer.Write(v.x);
            writer.Write(v.y);
            writer.Write(v.z);
        }

        static void Write(BinaryWriter writer, Quaternion q)
        {
            writer.Write(q.x);
            writer.Write(q.y);
            writer.Write(q.z);
            writer.Write(q.w);
        }

        static Vector3 ReadVector(BinaryReader reader) => new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

        static Quaternion ReadRotation(BinaryReader reader) =>
            new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
    }
}
