using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace BDY
{
    /// <summary>Oyuncunun kazma isteği: konum, yön, alet. Co-op'ta ağdan gönderilecek tek veri budur.</summary>
    public struct DigRequest
    {
        public int playerId;
        public int toolId;
        public Vector3 origin;
        public Vector3 direction;
        /// <summary>Basılı tutarak doldurulan darbe, 0-1 (Kıyamet ustalığı).</summary>
        public float charge;
    }

    public struct DigResult
    {
        public DigRequest request;
        public ToolDefinition tool;
        public Vector3 point;
        public float volume;      // kaldırılan m³
        public float rockShare;
    }

    /// <summary>Katalogdan alet siparişi.</summary>
    public struct BuyRequest
    {
        public int playerId;
        public int toolId;
    }

    public struct UpgradeRequest
    {
        public int playerId;
        public int toolId;
        public UpgradeTrack track;
    }

    public struct BuyContainerRequest
    {
        public int playerId;
        public int containerId;
    }

    /// <summary>Gökten düşen kutu.</summary>
    public class Delivery
    {
        public int playerId;
        public int toolId;
        public Vector3 position;
        public float landTime;
        /// <summary>Kutuda kap varsa sırası, alet varsa -1.</summary>
        public int containerId = -1;
    }

    /// <summary>Q tuşu: eldeki kovayı yere koy.</summary>
    public struct PutRequest
    {
        public int playerId;
        public Vector3 position;
    }

    /// <summary>E tuşu: kovaya boşalt, kovayı al ya da sat.</summary>
    public struct UseRequest
    {
        public int playerId;
    }

    /// <summary>
    /// Kazma, taşıma, para ve satışın tek yetkili yeri. Aleti, hızı, isabeti, kapasiteyi ve
    /// uzaklığı istemciye güvenmeden kendisi belirler.
    /// </summary>
    public partial class GameAuthority
    {
        public const int DoomToolId = 100;
        public const float UseRange = 3f;
        public const float FallTime = 2.5f;
        const int Nobody = -1;

        readonly VoxelTerrain terrain;
        readonly GameConfig config;
        readonly Queue<DigRequest> digs = new Queue<DigRequest>();
        readonly Queue<UseRequest> uses = new Queue<UseRequest>();
        readonly Queue<PutRequest> puts = new Queue<PutRequest>();
        readonly Queue<BuyRequest> buys = new Queue<BuyRequest>();
        readonly Queue<BuyContainerRequest> containerBuys = new Queue<BuyContainerRequest>();
        readonly Queue<UpgradeRequest> upgrades = new Queue<UpgradeRequest>();
        readonly Shop shop;
        readonly ContainerDefinition[] chain;
        public readonly List<Delivery> Deliveries = new List<Delivery>();
        /// <summary>Ekranda gösterilecek haber (patron, teslimat).</summary>
        public event Action<string> Notice;
        readonly Dictionary<int, float> nextAllowed = new Dictionary<int, float>();
        readonly Dictionary<int, Cargo> loads = new Dictionary<int, Cargo>();

        /// <summary>Oyuncunun yetkili konumu.</summary>
        public Func<int, Vector3> PlayerPosition;
        public Vector3 SellPosition;
        /// <summary>Ortak kova: ya bir oyuncunun elinde ya da yerde durur.</summary>
        public Cargo Bucket { get; private set; }
        public Vector3 BucketPosition { get; private set; }
        /// <summary>Takımın kabı var mı (kova ya da sepet)?</summary>
        public bool HasContainer => shop.Container >= 0;
        public ContainerDefinition Container => HasContainer ? config.containers[Math.Min(shop.Container, config.containers.Length - 1)] : null;
        /// <summary>Katalogdaki sırayla: kaplar, sonra el arabası.</summary>
        public IReadOnlyList<ContainerDefinition> CarryChain => chain;
        public bool ContainerOwned(int index) => shop.Container >= index;
        public bool ContainerOrdered(int index) => shop.OrderedContainer >= index;
        public bool BucketOnGround => HasContainer && holder == Nobody;
        int holder = Nobody;
        /// <summary>Yalnızca ölçüm koşusu için: yük tutulmaz, kazma hiç durmaz.</summary>
        public bool IgnoreCargo;
        /// <summary>Ortak kasa (₺).</summary>
        public double Money => shop.Money;

        public event Action<DigResult> Dug;
        /// <summary>Satılan yükün tutarı.</summary>
        public event Action<double> Sold;
        /// <summary>Hedef kap dolu olduğu için reddedilen kazma.</summary>
        public event Action<Cargo> Refused;

        public GameAuthority(VoxelTerrain terrain, GameConfig config)
        {
            this.terrain = terrain;
            this.config = config;
            // El arabası taşıma zincirinin son halkasıdır.
            chain = new List<ContainerDefinition>(config.containers) { config.wheelbarrow }.ToArray();
            shop = new Shop(config.tools, chain);
            Bucket = new Cargo();
            terrain.Simulating += Process;
            InitBoulders();
        }

        public ToolDefinition Tool(int toolId) =>
            toolId == DoomToolId ? config.doomShovelTest :
            toolId >= 0 && toolId < config.tools.Length ? config.tools[toolId] : null;

        public UpgradeLevels Levels(int playerId, int toolId) => toolId == DoomToolId ? UpgradeLevels.Max : shop.Levels(playerId, toolId);
        public bool Owns(int playerId, int toolId) => toolId == DoomToolId || shop.Owns(playerId, toolId);
        public bool Ordered(int playerId, int toolId) => shop.Ordered(playerId, toolId);
        public int UpgradeCost(int playerId, int toolId, UpgradeTrack track) => shop.UpgradeCost(playerId, toolId, track);

        public void Submit(BuyRequest request) => buys.Enqueue(request);
        public void Submit(BuyContainerRequest request) => containerBuys.Enqueue(request);
        public void Submit(UpgradeRequest request) => upgrades.Enqueue(request);

        /// <summary>Geçici test tuşu (F2).</summary>
        public void GiveTestMoney(double amount) => shop.Earn(amount);

        /// <summary>Ölçüm koşusu bütün aletleri kullanır.</summary>
        public void GrantAll(int playerId)
        {
            for (int i = 0; i < config.tools.Length; i++) shop.Deliver(playerId, i);
        }

        /// <summary>Oyuncunun yanındaki, yere inmiş kutu.</summary>
        public Delivery NearDelivery(int playerId)
        {
            Delivery nearest = null;
            foreach (var d in Deliveries)
            {
                if (d.playerId != playerId || Time.time < d.landTime || !Near(playerId, d.position)) continue;
                if (nearest == null || Distance(playerId, d.position) < Distance(playerId, nearest.position)) nearest = d;
            }
            return nearest;
        }

        float Distance(int playerId, Vector3 point) => (PlayerPosition(playerId) - point).sqrMagnitude;

        /// <summary>Kutular yan yana, boş olan ilk yere düşer.</summary>
        Vector3 FreeSlot()
        {
            for (int i = 0; ; i++)
            {
                var slot = SellPosition + new Vector3(-3.5f - 1.2f * i, 0f, 0.5f);
                if (!Deliveries.Exists(d => (d.position - slot).sqrMagnitude < 0.1f)) return slot;
            }
        }

        void Drop(int playerId, int toolId) => Deliveries.Add(new Delivery
        {
            playerId = playerId,
            toolId = toolId,
            position = FreeSlot(),
            landTime = Time.time + FallTime,
        });

        /// <summary>Aletin üstündeki yük. Sınır, verilen aletin taşıma sınırıdır.</summary>
        public Cargo Load(int playerId, int toolId)
        {
            if (!loads.TryGetValue(playerId, out var load)) loads[playerId] = load = new Cargo();
            var tool = Tool(toolId);
            if (tool != null)
            {
                load.Name = tool.displayName;
                // Büyük darbe tek seferde sığsın.
                load.Capacity = tool.Carry(Levels(playerId, toolId)) * (Mastered(playerId, toolId) ? Mathf.Max(1f, tool.masteryVolume) : 1f);
            }
            return load;
        }

        public bool HasBucket(int playerId) => holder == playerId;
        public bool NearSell(int playerId) => Near(playerId, SellPosition);
        public bool NearBucket(int playerId) => BucketOnGround && Near(playerId, BucketPosition);
        /// <summary>Satışta eldeki kovayla birlikte aletin üstündeki de sayılır.</summary>
        public double SaleValue(int playerId)
        {
            double value = loads.TryGetValue(playerId, out var load) ? load.Value(config.sand, config.rock) : 0;
            value += CarryValue(playerId);
            return HasBucket(playerId) ? value + Bucket.Value(config.sand, config.rock) : value;
        }

        /// <summary>E tuşu yerdeki kovaya boşaltır mı?</summary>
        public bool CanPour(int playerId) =>
            NearBucket(playerId) && !Bucket.IsFull && loads.TryGetValue(playerId, out var load) && load.Total > 0;


        bool Near(int playerId, Vector3 point) =>
            PlayerPosition != null && (PlayerPosition(playerId) - point).sqrMagnitude <= UseRange * UseRange;

        public void Submit(DigRequest request) => digs.Enqueue(request);
        public void Submit(UseRequest request) => uses.Enqueue(request);
        public void Submit(PutRequest request) => puts.Enqueue(request);

        /// <summary>Tepe sıfırlanınca yükler ve kasa da sıfırlanır.</summary>
        public void Reset()
        {
            digs.Clear();
            remoteDigs.Clear();
            uses.Clear();
            puts.Clear();
            Bucket.Empty();
            holder = Nobody;
            loads.Clear();
            buys.Clear();
            containerBuys.Clear();
            upgrades.Clear();
            Deliveries.Clear();
            ResetCarry();
            ResetBoulders();
            shop.Reset();
        }

        void Process()
        {
            while (buys.Count > 0) Execute(buys.Dequeue());
            while (containerBuys.Count > 0) Execute(containerBuys.Dequeue());
            while (upgrades.Count > 0) Execute(upgrades.Dequeue());
            while (uses.Count > 0) Execute(uses.Dequeue());
            while (puts.Count > 0) Execute(puts.Dequeue());
            while (digs.Count > 0) Execute(digs.Dequeue());
            while (remoteDigs.Count > 0) Execute(remoteDigs.Dequeue());
            if (BucketOnGround) Settle();
            ProcessCarry();
            if (Forward == null) UpdateBoulders();
            CheckBurial(0);
        }

        void Execute(UseRequest request)
        {
            int player = request.playerId;
            var box = NearDelivery(player);
            if (box != null)
            {
                Open(player, box);
                return;
            }
            if (UseCarry(player)) return;
            if (NearBucket(player))
            {
                if (CanPour(player)) loads[player].MoveTo(Bucket);
                else holder = player;
                return;
            }
            TrySell(player);
        }

        void TrySell(int player)
        {
            double value = SaleValue(player);
            if (!NearSell(player) || value <= 0) return;
            if (loads.TryGetValue(player, out var load)) load.Empty();
            if (HasBucket(player)) Bucket.Empty();
            EmptyCarry(player);
            shop.Earn(value);
            Sold?.Invoke(value);
        }

        void Open(int player, Delivery box)
        {
            Deliveries.Remove(box);
            if (box.containerId < 0)
            {
                shop.Deliver(player, box.toolId);
                Notice?.Invoke($"{Tool(box.toolId).displayName} senin! ({box.toolId + 1} tuşu)");
                return;
            }
            // İlk kap kutunun yerinde belirir; sonrakiler içindekiyle birlikte eskisinin yerini alır.
            if (!HasContainer)
            {
                holder = Nobody;
                BucketPosition = box.position;
            }
            shop.DeliverContainer(box.containerId);
            if (box.containerId == config.containers.Length)
            {
                // Kutu yerdeki sepetin yerine düşmüş olabilir; araba onun içinde belirmesin.
                var spot = box.position;
                if (BucketOnGround && (BucketPosition - spot).sqrMagnitude < 2.25f) spot = BucketPosition + Vector3.left * 1.6f;
                AddBarrow(config.wheelbarrow, spot, 180f);
                Notice?.Invoke("El arabası takımın!");
                return;
            }
            var container = config.containers[box.containerId];
            Bucket.Name = container.displayName;
            Bucket.Capacity = container.capacity;
            Notice?.Invoke($"{container.displayName} takımın!");
        }

        void Execute(BuyContainerRequest request)
        {
            if (!shop.TryOrderContainer(request.containerId)) return;
            Drop(request.playerId, -1);
            Deliveries[Deliveries.Count - 1].containerId = request.containerId;
            Notice?.Invoke($"{chain[request.containerId].displayName} yolda. Satış noktasının yanına bak.");
        }

        void Execute(BuyRequest request)
        {
            if (!shop.TryOrder(request.playerId, request.toolId)) return;
            Drop(request.playerId, request.toolId);
            Notice?.Invoke($"{Tool(request.toolId).displayName} yolda. Satış noktasının yanına bak.");
        }

        void Execute(UpgradeRequest request) => shop.TryUpgrade(request.playerId, request.toolId, request.track);

        void Execute(PutRequest request)
        {
            if (PutCarry(request)) return;
            if (!HasBucket(request.playerId) || !Near(request.playerId, request.position)) return;
            holder = Nobody;
            BucketPosition = request.position;
            Settle();
        }

        /// <summary>Kova zemine oturur: altı kazılırsa düşer, üstüne kum akarsa yüzeye çıkar.</summary>
        void Settle()
        {
            var p = BucketPosition;
            p.y = terrain.World.Raycast(p + Vector3.up * 0.5f, Vector3.down, 40f, out var ground) ? ground.y : 0f;
            BucketPosition = p;
        }

        void Execute(DigRequest request)
        {
            var tool = Tool(request.toolId);
            if (tool == null || !Owns(request.playerId, request.toolId) || HandsBusy(request.playerId)) return;

            var levels = Levels(request.playerId, request.toolId);
            nextAllowed.TryGetValue(request.playerId, out float next);
            float now = Time.time;
            // Saplama bekleme süresine takılmaz: havada kalma süresi kısadır.
            bool slam = CanSlam(request.playerId, request.toolId);
            if (!slam && now < next - 0.05f) return;

            float3 direction = math.normalize((float3)request.direction);
            if (!Aim(request.origin, direction, Reach(tool, slam), out var hit, out var boulder)) return;

            bool carries = !IgnoreCargo && request.toolId != DoomToolId;
            var cargo = Load(request.playerId, request.toolId);
            if (carries && cargo.IsFull)
            {
                Refused?.Invoke(cargo);
                return;
            }
            nextAllowed[request.playerId] = math.max(next, now - 0.05f) + Interval(request.playerId, request.toolId);
            if (slam) slammed.Add(request.playerId);

            float volume = tool.VolumePerHit(levels) * MasteryBoost(tool, Mastered(request.playerId, request.toolId), request.charge, slam);
            if (carries) volume = math.min(volume, (float)cargo.Free);
            if (Forward != null)
            {
                Forward(new RemoteDig { request = request, levels = levels, slam = slam, room = carries ? (float)cargo.Free : float.MaxValue });
                return;
            }
            double removed = Cut(tool, levels, direction, hit, boulder, volume, out float rockShare);
            Collect(new DigResult
            {
                request = request, tool = tool, point = hit, volume = (float)removed, rockShare = rockShare,
            });
        }

        static float Reach(ToolDefinition tool, bool slam) => tool.range + (slam ? 1.5f : 0f);

        /// <summary>Vuruşun değdiği yer. Kopmuş kaya araziden öndeyse vuruş ona gider.</summary>
        bool Aim(Vector3 origin, float3 direction, float range, out float3 hit, out Boulder boulder)
        {
            bool ground = terrain.World.Raycast(origin, direction, range, out hit);
            boulder = AimedBoulder(origin, (Vector3)direction, ground ? math.distance((float3)origin, hit) : range, out var onBoulder);
            if (boulder != null) hit = onBoulder;
            return ground || boulder != null;
        }

        /// <summary>Araziden ya da kopmuş kayadan volume kadar koparır.</summary>
        double Cut(ToolDefinition tool, UpgradeLevels levels, float3 direction, float3 hit, Boulder boulder, float volume, out float rockShare)
        {
            var world = terrain.World;
            rockShare = 1f;
            if (boulder != null) return ChipBoulder(boulder, hit, volume * tool.RockFactor(levels));
            float depth = math.pow(volume * 3f / (2f * math.PI), 1f / 3f) * 0.3f;
            // Kuma vurulduysa alet yanındaki, üstündeki kayayı almaz; kayayı kazmak için kayaya vurulur.
            float rockFactor = world.IsRock(hit + direction * (world.access.voxel * 0.5f)) ? tool.RockFactor(levels) : 0f;
            return world.Dig(hit + direction * depth, direction, tool.shapeAxes, tool.shapeExponent, volume, rockFactor, out rockShare);
        }

        /// <summary>Kazılan alete dolar, taş kopabilir, vuruş duyurulur.</summary>
        void Collect(DigResult result)
        {
            int player = result.request.playerId, toolId = result.request.toolId;
            if (!IgnoreCargo && toolId != DoomToolId)
            {
                var cargo = Load(player, toolId);
                float share = result.rockShare;
                double kept = BreakOff(player, result.volume, ref share, result.point, result.request.direction);
                // Ağda yanıt beklerken atılan vuruşlar aletin sınırını aşmasın.
                if (Forward != null) kept = math.min(kept, cargo.Free);
                cargo.Add(kept, share);
            }
            Fling(player, toolId, result.point, result.request.direction);
            Dug?.Invoke(result);
        }
    }
}
