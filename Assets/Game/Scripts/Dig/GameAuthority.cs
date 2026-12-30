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
    }

    public struct DigResult
    {
        public DigRequest request;
        public ToolDefinition tool;
        public Vector3 point;
        public float volume;      // kaldırılan m³
        public float rockShare;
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

        readonly VoxelTerrain terrain;
        readonly GameConfig config;
        readonly Queue<DigRequest> digs = new Queue<DigRequest>();
        readonly Queue<UseRequest> uses = new Queue<UseRequest>();
        readonly Queue<PutRequest> puts = new Queue<PutRequest>();
        readonly Dictionary<int, float> nextAllowed = new Dictionary<int, float>();
        readonly Dictionary<int, Cargo> loads = new Dictionary<int, Cargo>();

        /// <summary>Oyuncunun yetkili konumu.</summary>
        public Func<int, Vector3> PlayerPosition;
        public Vector3 SellPosition;
        /// <summary>Yalnızca ölçüm koşusu için: yük tutulmaz, kazma hiç durmaz.</summary>
        public bool IgnoreCargo;
        /// <summary>Ortak kasa (₺).</summary>
        public double Money { get; private set; }

        public event Action<DigResult> Dug;
        /// <summary>Satılan yükün tutarı.</summary>
        public event Action<double> Sold;
        /// <summary>Hedef kap dolu olduğu için reddedilen kazma.</summary>
        public event Action<Cargo> Refused;

        public GameAuthority(VoxelTerrain terrain, GameConfig config)
        {
            this.terrain = terrain;
            this.config = config;
            terrain.Simulating += Process;
        }

        public ToolDefinition Tool(int toolId) =>
            toolId == DoomToolId ? config.doomShovelTest :
            toolId >= 0 && toolId < config.tools.Length ? config.tools[toolId] : null;

        /// <summary>Geliştirme satın alma sonraki parçada; yalnızca geçici test küreği tam geliştirilmiştir.</summary>
        public UpgradeLevels Levels(int playerId, int toolId) => toolId == DoomToolId ? UpgradeLevels.Max : default;

        /// <summary>Aletin üstündeki yük. Sınır, verilen aletin taşıma sınırıdır.</summary>
        public Cargo Load(int playerId, int toolId)
        {
            if (!loads.TryGetValue(playerId, out var load)) loads[playerId] = load = new Cargo();
            var tool = Tool(toolId);
            if (tool != null)
            {
                load.Name = tool.displayName;
                load.Capacity = tool.carryCapacity;
            }
            return load;
        }

        public void Submit(DigRequest request) => digs.Enqueue(request);
        public void Submit(UseRequest request) => uses.Enqueue(request);
        public void Submit(PutRequest request) => puts.Enqueue(request);

        /// <summary>Tepe sıfırlanınca yükler ve kasa da sıfırlanır.</summary>
        public void Reset()
        {
            digs.Clear();
            uses.Clear();
            puts.Clear();
            ResetCarriers();
            loads.Clear();
            Money = 0;
        }

        void Process()
        {
            while (uses.Count > 0) Execute(uses.Dequeue());
            while (puts.Count > 0) Execute(puts.Dequeue());
            while (digs.Count > 0) Execute(digs.Dequeue());
            SettleCarriers();
        }

        void Execute(DigRequest request)
        {
            var tool = Tool(request.toolId);
            if (tool == null) return;
            if (Held(request.playerId)?.Definition.needsBothHands == true) return;

            var levels = Levels(request.playerId, request.toolId);
            nextAllowed.TryGetValue(request.playerId, out float next);
            float now = Time.time;
            if (now < next - 0.05f) return;

            var world = terrain.World;
            float3 direction = math.normalize((float3)request.direction);
            if (!world.Raycast(request.origin, direction, tool.range, out var hit)) return;

            bool carries = !IgnoreCargo && request.toolId != DoomToolId;
            var cargo = Load(request.playerId, request.toolId);
            if (carries && cargo.IsFull)
            {
                Refused?.Invoke(cargo);
                return;
            }
            nextAllowed[request.playerId] = math.max(next, now - 0.05f) + tool.Interval(levels);

            float volume = tool.VolumePerHit(levels);
            if (carries) volume = math.min(volume, (float)cargo.Free);
            float depth = math.pow(volume * 3f / (2f * math.PI), 1f / 3f) * 0.3f;
            double removed = world.Dig(hit + direction * depth, direction, tool.shapeAxes, tool.shapeExponent,
                volume, tool.RockFactor(levels), out float rockShare);
            if (carries) cargo.Add(removed, rockShare);

            Dug?.Invoke(new DigResult
            {
                request = request, tool = tool, point = hit, volume = (float)removed, rockShare = rockShare,
            });
        }
    }
}
