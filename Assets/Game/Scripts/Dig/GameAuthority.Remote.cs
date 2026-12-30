using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace BDY
{
    /// <summary>
    /// Misafirin ev sahibine yolladığı kazma. Aletler ve yük henüz ortak olmadığı için seviyeyi ve
    /// alette kalan yeri misafir bildirir; nişanı, hızı ve kazıyı ev sahibi kendisi yapar.
    /// </summary>
    public struct RemoteDig
    {
        public DigRequest request;
        public UpgradeLevels levels;
        public bool slam;
        public float room;   // alete sığacak hacim (m³)
    }

    /// <summary>Uzaktan kazma: misafirde istek iletilir, ev sahibinde yürütülür.</summary>
    public partial class GameAuthority
    {
        const float RemoteJitter = 0.3f;   // ağda birbirine yaklaşan vuruşlar kaybolmasın (sn)
        const float RemoteSlamGap = 0.4f;

        /// <summary>Doluysa bu makine misafirdir: araziye dokunmaz, kazmayı buraya verir.</summary>
        public Action<RemoteDig> Forward;
        readonly Queue<RemoteDig> remoteDigs = new Queue<RemoteDig>();
        readonly Dictionary<int, float> nextSlam = new Dictionary<int, float>();

        public void Submit(RemoteDig dig) => remoteDigs.Enqueue(dig);

        void Execute(RemoteDig dig)
        {
            var request = dig.request;
            var tool = Tool(request.toolId);
            if (tool == null) return;
            bool doom = request.toolId == DoomToolId;
            var levels = doom ? UpgradeLevels.Max : new UpgradeLevels
            {
                width = Mathf.Clamp(dig.levels.width, 0, ToolDefinition.MaxLevel),
                speed = Mathf.Clamp(dig.levels.speed, 0, ToolDefinition.MaxLevel),
                power = Mathf.Clamp(dig.levels.power, 0, ToolDefinition.MaxLevel),
            };
            bool mastered = !doom && levels.Equals(UpgradeLevels.Max);
            bool slam = dig.slam && mastered && tool.visual == ToolVisual.SteelShovel;

            var clock = slam ? nextSlam : nextAllowed;
            clock.TryGetValue(request.playerId, out float next);
            if (Time.time < next - RemoteJitter) return;
            clock[request.playerId] = math.max(next, Time.time) + (slam ? RemoteSlamGap : Interval(tool, levels, mastered));

            float3 direction = math.normalize((float3)request.direction);
            if (!Aim(request.origin, direction, Reach(tool, slam), out var hit, out var boulder)) return;
            float volume = math.min(tool.VolumePerHit(levels) * MasteryBoost(tool, mastered, request.charge, slam), dig.room);
            if (!(volume > 0f)) return;
            double removed = Cut(tool, levels, direction, hit, boulder, volume, out float rockShare);
            Dug?.Invoke(new DigResult { request = request, tool = tool, point = hit, volume = (float)removed, rockShare = rockShare });
        }

        /// <summary>Misafirde: ev sahibinin yaptığı kazı. Kendi vuruşumuzsa yük alete dolar.</summary>
        public void Confirm(DigResult result)
        {
            if (result.request.playerId == 0) Collect(result);
            else Dug?.Invoke(result);
        }

        /// <summary>Misafirde: ev sahibinde çarpan kayanın sesi ve tozu.</summary>
        public void ShowRockHit(Vector3 point, float speed) => RockHit?.Invoke(point, speed);
    }
}
