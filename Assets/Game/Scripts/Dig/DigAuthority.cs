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

    /// <summary>
    /// Kazmanın tek yetkili yeri. Aleti, hızı ve isabeti istemciye güvenmeden kendisi belirler.
    /// </summary>
    public class DigAuthority
    {
        public const int DoomToolId = 100;

        readonly VoxelTerrain terrain;
        readonly GameConfig config;
        readonly Queue<DigRequest> queue = new Queue<DigRequest>();
        readonly Dictionary<int, float> nextAllowed = new Dictionary<int, float>();

        public event Action<DigResult> Dug;

        public DigAuthority(VoxelTerrain terrain, GameConfig config)
        {
            this.terrain = terrain;
            this.config = config;
            terrain.Simulating += Process;
        }

        public ToolDefinition Tool(int toolId) =>
            toolId == DoomToolId ? config.doomShovelTest :
            toolId >= 0 && toolId < config.tools.Length ? config.tools[toolId] : null;

        /// <summary>Aşama 1'de geliştirme satın alınmaz; yalnızca geçici test küreği tam geliştirilmiştir.</summary>
        public UpgradeLevels Levels(int playerId, int toolId) => toolId == DoomToolId ? UpgradeLevels.Max : default;

        public void Submit(DigRequest request) => queue.Enqueue(request);

        void Process()
        {
            while (queue.Count > 0) Execute(queue.Dequeue());
        }

        void Execute(DigRequest request)
        {
            var tool = Tool(request.toolId);
            if (tool == null) return;

            var levels = Levels(request.playerId, request.toolId);
            nextAllowed.TryGetValue(request.playerId, out float next);
            float now = Time.time;
            if (now < next - 0.05f) return;

            var world = terrain.World;
            float3 direction = math.normalize((float3)request.direction);
            if (!world.Raycast(request.origin, direction, tool.range, out var hit)) return;
            nextAllowed[request.playerId] = math.max(next, now - 0.05f) + tool.Interval(levels);

            float volume = tool.VolumePerHit(levels);
            float depth = math.pow(volume * 3f / (2f * math.PI), 1f / 3f) * 0.3f;
            double removed = world.Dig(hit + direction * depth, direction, tool.shapeAxes, tool.shapeExponent,
                volume, tool.RockFactor(levels), out float rockShare);

            Dug?.Invoke(new DigResult
            {
                request = request, tool = tool, point = hit, volume = (float)removed, rockShare = rockShare,
            });
        }
    }
}
