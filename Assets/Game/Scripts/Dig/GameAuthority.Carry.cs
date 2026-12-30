using System;
using System.Collections.Generic;
using UnityEngine;

namespace BDY
{
    /// <summary>Devrilen arabadan saçılan yük. Kaybolmaz; geri toplanır.</summary>
    public class Heap
    {
        public Vector3 position;
        public readonly Cargo cargo = new Cargo { Name = "Yığın" };
    }

    /// <summary>E tuşunun el arabası, yığın ve taşlarla yapacağı iş.</summary>
    public enum CarryUse { None, Sell, Stand, Scoop, Pour, Transfer, Grab, TakeStone, StowStone }

    /// <summary>El arabası ve saçılan yük.</summary>
    public partial class GameAuthority
    {
        /// <summary>Oyuncunun yetkili bakış yönü (derece).</summary>
        public Func<int, float> PlayerYaw;
        public Wheelbarrow Barrow { get; private set; }
        public readonly List<Heap> Heaps = new List<Heap>();

        public void AddBarrow(ContainerDefinition definition, Vector3 position, float yaw)
        {
            Barrow = Wheelbarrow.Create(definition, config, terrain, id => PlayerPosition(id), id => PlayerYaw(id), position, yaw);
            Barrow.Spilled += OnSpilled;
        }

        public bool Pushing(int playerId) => Barrow != null && Barrow.Holder == playerId;
        /// <summary>İki el de dolu: kazılamaz, kap alınamaz.</summary>
        public bool HandsBusy(int playerId) => Pushing(playerId) || HeldStone(playerId) != null;

        bool NearBarrow(int playerId) => Barrow != null && !Barrow.Pushed && Near(playerId, Barrow.transform.position);

        Heap NearHeap(int playerId)
        {
            Heap best = null;
            foreach (var heap in Heaps)
                if (Near(playerId, heap.position) && (best == null || Distance(playerId, heap.position) < Distance(playerId, best.position)))
                    best = heap;
            return best;
        }

        /// <summary>Yığın nereye toplanır: eldeki kap, yandaki araba, o da olmazsa aletin üstü.</summary>
        Cargo ScoopTarget(int playerId)
        {
            if (HasBucket(playerId)) return Bucket.IsFull ? null : Bucket;
            if (NearBarrow(playerId) && !Barrow.Tipped && !Barrow.Cargo.IsFull) return Barrow.Cargo;
            return loads.TryGetValue(playerId, out var load) && !load.IsFull ? load : null;
        }

        /// <summary>E tuşunun arabayla ne yapacağı; None ise kova, kutu ve satış kuralları işler.</summary>
        public CarryUse PeekCarry(int playerId)
        {
            if (Pushing(playerId)) return NearSell(playerId) && SaleValue(playerId) > 0 ? CarryUse.Sell : CarryUse.None;
            var held = HeldStone(playerId);
            if (held != null)
                return NearSell(playerId) ? CarryUse.Sell :
                    StowTarget(playerId, held) != null ? CarryUse.StowStone : CarryUse.None;
            // Dolu kapla tezgâha gelen oyuncu satar.
            if (HasBucket(playerId) && Bucket.Total > 0 && NearSell(playerId)) return CarryUse.None;
            bool near = NearBarrow(playerId);
            if (near && Barrow.Tipped) return CarryUse.Stand;
            // Eli boşken en yakındaki şey taşsa taş alınır.
            var stone = HasBucket(playerId) ? null : NearStone(playerId);
            if (stone != null)
            {
                float d = Distance(playerId, stone.transform.position);
                if ((!near || d < Distance(playerId, Barrow.transform.position)) &&
                    (!NearBucket(playerId) || d < Distance(playerId, BucketPosition)))
                    return CarryUse.TakeStone;
            }
            if (NearHeap(playerId) != null && ScoopTarget(playerId) != null) return CarryUse.Scoop;
            if (!near) return CarryUse.None;
            if (NearBucket(playerId) && Distance(playerId, BucketPosition) < Distance(playerId, Barrow.transform.position))
                return CarryUse.None;
            bool room = !Barrow.Cargo.IsFull;
            if (room && loads.TryGetValue(playerId, out var load) && load.Total > 0) return CarryUse.Pour;
            if (HasBucket(playerId)) return room && Bucket.Total > 0 ? CarryUse.Transfer : CarryUse.None;
            return CarryUse.Grab;
        }

        /// <summary>true dönerse E tuşu burada tüketilmiştir.</summary>
        bool UseCarry(int player)
        {
            switch (PeekCarry(player))
            {
                case CarryUse.Sell: TrySell(player); return true;
                case CarryUse.Stand: Barrow.Right(); return true;
                case CarryUse.Scoop:
                    var heap = NearHeap(player);
                    heap.cargo.MoveTo(ScoopTarget(player));
                    if (heap.cargo.Total < 1e-4) Heaps.Remove(heap);
                    return true;
                case CarryUse.Pour: loads[player].MoveTo(Barrow.Cargo); return true;
                case CarryUse.Transfer: Bucket.MoveTo(Barrow.Cargo); return true;
                case CarryUse.Grab: Barrow.Grab(player); return true;
                case CarryUse.TakeStone: NearStone(player).Grab(player); return true;
                case CarryUse.StowStone: Stow(player); return true;
                // Eller doluyken E başka bir şey yapmaz.
                default: return HandsBusy(player);
            }
        }

        bool PutCarry(PutRequest request)
        {
            var stone = HeldStone(request.playerId);
            if (stone != null)
            {
                DropStone(request.playerId, stone);
                return true;
            }
            if (!Pushing(request.playerId)) return false;
            Barrow.Release();
            return true;
        }

        double CarryValue(int playerId) => (Pushing(playerId) ? Barrow.Cargo.Value(config.sand, config.rock) : 0) + StoneValue(playerId);

        void EmptyCarry(int playerId)
        {
            if (Pushing(playerId)) Barrow.Cargo.Empty();
            var stone = HeldStone(playerId);
            if (stone != null) Remove(stone);
        }

        void OnSpilled()
        {
            var at = Barrow.transform.position;
            var heap = new Heap { position = at + Quaternion.Euler(0, Barrow.transform.eulerAngles.y, 0) * Vector3.right * 0.9f };
            heap.cargo.Capacity = Barrow.Cargo.Total;
            Barrow.Cargo.MoveTo(heap.cargo);
            Settle(heap);
            Heaps.Add(heap);
            Notice?.Invoke("El arabası devrildi! Yük yerde, E ile topla.");
        }

        void Settle(Heap heap)
        {
            var p = heap.position;
            p.y = terrain.World.Raycast(p + Vector3.up * 1f, Vector3.down, 40f, out var ground) ? ground.y : 0f;
            heap.position = p;
        }

        void ProcessCarry()
        {
            foreach (var heap in Heaps) Settle(heap);
            CarryStones();
        }

        void ResetCarry()
        {
            Heaps.Clear();
            ResetStones();
            // Araba satın alınır; sıfırlamada o da gider.
            if (Barrow != null) UnityEngine.Object.Destroy(Barrow.gameObject);
            Barrow = null;
        }
    }
}
