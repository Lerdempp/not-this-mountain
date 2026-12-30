using System;
using System.Collections.Generic;
using UnityEngine;

namespace BDY
{
    /// <summary>E tuşunun o an yapacağı iş.</summary>
    public enum UseKind
    {
        None,
        /// <summary>Aletin üstündekini ve elindekini sat.</summary>
        Sell,
        /// <summary>Aletin üstündekini yerdeki kaba boşalt.</summary>
        Pour,
        /// <summary>Elindeki kabı yerdeki kaba boşalt.</summary>
        Transfer,
        /// <summary>Yerdeki kabı al.</summary>
        PickUp,
    }

    public struct UseTarget
    {
        public UseKind kind;
        public Carrier carrier;
    }

    /// <summary>Taşıma kapları, boşaltma, alma, bırakma ve satış.</summary>
    public partial class GameAuthority
    {
        readonly List<Carrier> carriers = new List<Carrier>();
        public IReadOnlyList<Carrier> Carriers => carriers;

        /// <summary>Yeni kap koyar. Katalogdan alınan kaplar da buradan eklenir.</summary>
        public Carrier AddContainer(ContainerDefinition definition, Vector3 position, float yaw = 0f)
        {
            var carrier = new Carrier
            {
                Definition = definition,
                Cargo = new Cargo { Name = definition.displayName, Capacity = definition.capacity },
                Position = position, Yaw = yaw, Start = position, StartYaw = yaw,
            };
            carriers.Add(carrier);
            return carrier;
        }

        /// <summary>Oyuncunun elindeki kap; yoksa null.</summary>
        public Carrier Held(int playerId)
        {
            foreach (var carrier in carriers)
                if (carrier.Holder == playerId) return carrier;
            return null;
        }

        /// <summary>Oyuncunun uzanabildiği, yerdeki en yakın kap; yoksa null.</summary>
        public Carrier Nearest(int playerId)
        {
            if (PlayerPosition == null) return null;
            var from = PlayerPosition(playerId);
            Carrier best = null;
            float distance = UseRange * UseRange;
            foreach (var carrier in carriers)
            {
                float d = (carrier.Position - from).sqrMagnitude;
                if (!carrier.OnGround || d > distance) continue;
                best = carrier;
                distance = d;
            }
            return best;
        }

        public bool NearSell(int playerId) => Near(playerId, SellPosition);

        /// <summary>Satışta elindeki kapla birlikte aletin üstündeki de sayılır.</summary>
        public double SaleValue(int playerId)
        {
            double value = loads.TryGetValue(playerId, out var load) ? load.Value(config.sand, config.rock) : 0;
            var held = Held(playerId);
            return held != null ? value + held.Cargo.Value(config.sand, config.rock) : value;
        }

        /// <summary>E tuşunun ne yapacağını söyler; ekrandaki ipucu da buradan gelir.</summary>
        public UseTarget PeekUse(int playerId)
        {
            var held = Held(playerId);
            var near = Nearest(playerId);
            bool full = held != null && held.Cargo.Total > 0;
            bool sells = NearSell(playerId) && SaleValue(playerId) > 0;
            bool room = near != null && !near.Cargo.IsFull;

            // Dolu kapla tezgâha gelen oyuncu, yanda duran kaba değil tezgâha boşaltır.
            if (sells && full) return new UseTarget { kind = UseKind.Sell };
            if (room && loads.TryGetValue(playerId, out var load) && load.Total > 0)
                return new UseTarget { kind = UseKind.Pour, carrier = near };
            if (room && full) return new UseTarget { kind = UseKind.Transfer, carrier = near };
            if (sells) return new UseTarget { kind = UseKind.Sell };
            if (near != null && held == null) return new UseTarget { kind = UseKind.PickUp, carrier = near };
            return default;
        }

        bool Near(int playerId, Vector3 point) =>
            PlayerPosition != null && (PlayerPosition(playerId) - point).sqrMagnitude <= UseRange * UseRange;

        void Execute(UseRequest request)
        {
            int player = request.playerId;
            var target = PeekUse(player);
            switch (target.kind)
            {
                case UseKind.Sell:
                    double value = SaleValue(player);
                    if (loads.TryGetValue(player, out var sold)) sold.Empty();
                    Held(player)?.Cargo.Empty();
                    Money += value;
                    Sold?.Invoke(value);
                    break;
                case UseKind.Pour:
                    loads[player].MoveTo(target.carrier.Cargo);
                    break;
                case UseKind.Transfer:
                    Held(player).Cargo.MoveTo(target.carrier.Cargo);
                    break;
                case UseKind.PickUp:
                    target.carrier.Holder = player;
                    break;
            }
        }

        void Execute(PutRequest request)
        {
            var held = Held(request.playerId);
            if (held == null || !Near(request.playerId, request.position)) return;
            held.Holder = Carrier.Nobody;
            held.Position = request.position;
            var forward = request.position - PlayerPosition(request.playerId);
            forward.y = 0;
            if (forward.sqrMagnitude > 0.01f) held.Yaw = Quaternion.LookRotation(forward).eulerAngles.y;
            Settle(held);
        }

        /// <summary>Kap zemine oturur: altı kazılırsa düşer, üstüne kum akarsa yüzeye çıkar.</summary>
        void Settle(Carrier carrier)
        {
            var p = carrier.Position;
            p.y = terrain.World.Raycast(p + Vector3.up * 0.5f, Vector3.down, 40f, out var ground) ? ground.y : 0f;
            carrier.Position = p;
        }

        void SettleCarriers()
        {
            foreach (var carrier in carriers)
                if (carrier.OnGround) Settle(carrier);
        }

        void ResetCarriers()
        {
            foreach (var carrier in carriers)
            {
                carrier.Cargo.Empty();
                carrier.Holder = Carrier.Nobody;
                carrier.Position = carrier.Start;
                carrier.Yaw = carrier.StartYaw;
            }
        }
    }
}
