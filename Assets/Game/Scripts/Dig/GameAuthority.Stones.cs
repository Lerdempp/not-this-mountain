using System.Collections.Generic;
using UnityEngine;

namespace BDY
{
    /// <summary>Kayadan kopan büyük taşlar: oluşma, alma, bırakma, kaba koyma.</summary>
    public partial class GameAuthority
    {
        public readonly List<Stone> Stones = new List<Stone>();
        double brokenRock;
        float nextStone;
        Material stoneMaterial;

        public Stone HeldStone(int playerId)
        {
            foreach (var stone in Stones)
                if (stone.Holder == playerId) return stone;
            return null;
        }

        public Stone NearStone(int playerId)
        {
            Stone best = null;
            foreach (var stone in Stones)
                if (!stone.Held && Near(playerId, stone.transform.position) &&
                    (best == null || Distance(playerId, stone.transform.position) < Distance(playerId, best.transform.position)))
                    best = stone;
            return best;
        }

        public Stone SpawnStone(float volume, Vector3 position, Vector3 velocity)
        {
            if (stoneMaterial == null)
            {
                stoneMaterial = new Material(config.skinMaterial);
                stoneMaterial.SetColor("_BaseColor", config.rock.color);
                stoneMaterial.SetFloat("_Smoothness", 0.05f);
            }
            var stone = Stone.Create(volume, position, velocity, terrain, stoneMaterial);
            Stones.Add(stone);
            return stone;
        }

        /// <summary>
        /// Kazılan kayanın bir kısmı alete dolmaz, büyük taş olarak kopar. Alete girecek hacmi döndürür
        /// ve rockShare'i ona göre günceller.
        /// </summary>
        public double BreakOff(int playerId, double removed, ref float rockShare, Vector3 point, Vector3 digDirection)
        {
            double rock = removed * rockShare;
            if (rock <= 0 || Stones.Count >= config.maxStones) return removed;

            double broken = rock * config.stoneShare;
            brokenRock += broken;
            if (nextStone <= 0) nextStone = Random.Range(config.stoneVolume.x, config.stoneVolume.y);
            if (brokenRock >= nextStone)
            {
                // Kazılan çukura geri düşüp sıkışmasın: oyuncuya doğru fırlar.
                var toPlayer = PlayerPosition(playerId) - point;
                toPlayer.y = 0;
                toPlayer.Normalize();
                SpawnStone(nextStone, point - digDirection.normalized * 0.4f + toPlayer * 0.3f + Vector3.up * 0.4f,
                    toPlayer * 1.6f + Vector3.up * 2.8f);
                brokenRock -= nextStone;
                nextStone = 0;
                Notice?.Invoke("Büyük bir taş koptu!");
            }

            double left = removed - broken;
            rockShare = left > 0 ? (float)((rock - broken) / left) : 0f;
            return left;
        }

        /// <summary>Eldeki taşın konabileceği kap: ayaktaki araba ya da yerdeki kova, sepet.</summary>
        Cargo StowTarget(int playerId, Stone stone)
        {
            if (NearBarrow(playerId) && !Barrow.Tipped && Barrow.Cargo.Free >= stone.Volume) return Barrow.Cargo;
            return NearBucket(playerId) && Bucket.Free >= stone.Volume ? Bucket : null;
        }

        double StoneValue(int playerId)
        {
            var stone = HeldStone(playerId);
            return stone != null ? stone.Volume * config.rock.pricePerCubicMeter : 0;
        }

        void Remove(Stone stone)
        {
            Stones.Remove(stone);
            Object.Destroy(stone.gameObject);
        }

        void Stow(int playerId)
        {
            var stone = HeldStone(playerId);
            StowTarget(playerId, stone).Add(stone.Volume, 1f);
            Remove(stone);
        }

        void DropStone(int playerId, Stone stone)
        {
            var forward = Quaternion.Euler(0, PlayerYaw(playerId), 0) * Vector3.forward;
            var position = PlayerPosition(playerId) + forward * (0.6f + stone.Radius) + Vector3.up * 1.05f;
            stone.Drop(position, forward * 2f + Vector3.up * 0.5f);
        }

        /// <summary>Eldeki taşlar oyuncuyu izler.</summary>
        void CarryStones()
        {
            foreach (var stone in Stones)
            {
                if (!stone.Held) continue;
                float yaw = PlayerYaw(stone.Holder);
                var forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                stone.Follow(PlayerPosition(stone.Holder) + forward * (0.65f + stone.Radius) + Vector3.up * 0.95f, yaw);
            }
        }

        void ResetStones()
        {
            foreach (var stone in Stones) Object.Destroy(stone.gameObject);
            Stones.Clear();
            brokenRock = 0;
            nextStone = 0;
        }
    }
}
