using System;
using UnityEngine;

namespace BDY
{
    /// <summary>
    /// Kum altında kalma: baş kuma gömülürse oyuncu ölmüş sayılır ve başlangıca döner. Tek ceza
    /// elindeki kumdur. Arkadaşın kurtarması Aşama 4'te gelecek.
    /// </summary>
    public partial class GameAuthority
    {
        const float HeadHeight = 1.5f, SuffocateSeconds = 0.25f;

        /// <summary>Oyuncuyu başlangıç noktasına taşır.</summary>
        public event Action<int> Buried;
        float buriedFor;

        void CheckBurial(int playerId)
        {
            // Ölçüm koşusu oyuncuyu kayan yamaçlara koyar; yeri değişmemeli.
            if (PlayerPosition == null || IgnoreCargo) return;
            var head = PlayerPosition(playerId) + Vector3.up * HeadHeight;
            buriedFor = terrain.World.Density(head) >= 0.5f ? buriedFor + Time.deltaTime : 0f;
            if (buriedFor < SuffocateSeconds) return;

            buriedFor = 0;
            if (loads.TryGetValue(playerId, out var load)) load.Empty();
            if (HasBucket(playerId)) Bucket.Empty();
            if (Pushing(playerId)) Barrow.Release();
            Buried?.Invoke(playerId);
            Notice?.Invoke("Kum altında kaldın! Elindeki kum gitti.");
        }
    }
}
