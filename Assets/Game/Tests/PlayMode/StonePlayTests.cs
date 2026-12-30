using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BDY.PlayTests
{
    public class StonePlayTests : GameTestBase
    {
        IEnumerator StandBy(Stone stone)
        {
            var at = stone.transform.position;
            yield return Stand(new Vector3(at.x, 0.1f, at.z + 1.6f), at);
        }

        [UnityTest]
        public IEnumerator DiggingRockBreaksOffStones()
        {
            game.Authority.GrantAll(0);
            yield return Wait();
            game.User.Equip(2);
            var world = game.Terrain.World;
            world.hill.Rock(0, out var center, out var radius);
            var top = (Vector3)center + Vector3.up * radius.y;
            int hits = 0; float rock = 0; var lastHit = Vector3.zero;
            authority.Dug += r => { hits++; rock += r.volume * r.rockShare; lastHit = r.point; };

            for (int i = 0; i < 40 && authority.Stones.Count == 0; i++)
            {
                authority.Load(0, 2).Empty();
                game.Player.Teleport(top + new Vector3(0, 0.2f, 1f), 180f, 60f);
                // Hep aynı yere vurunca dar bir kuyu açılıp ışın dibe yetişmiyor; vuruş yeri gezdirilir.
                var shift = new Vector3((i % 5 - 2) * 0.35f, 0, (i / 5 % 4 - 1.5f) * 0.35f);
                authority.Submit(new DigRequest { playerId = 0, toolId = 2, origin = top + shift + Vector3.up * 1.5f, direction = Vector3.down });
                yield return Wait(0.9f);
            }
            Assert.Greater(authority.Stones.Count, 0, $"kaya kazınca taş kopmalı: {hits} vuruş, {rock:0.000} m³ kaya, son isabet {lastHit}, tepe {top}");
            yield return Wait(2.5f);
            var stone = authority.Stones[0];
            Assert.Greater(stone.transform.position.y, 1f, "taş arazinin içinden düşmemeli");
            // Kazan oyuncunun durduğu yerden bakınca taş ortada olmalı.
            var from = game.Player.Eye.transform.position;
            Assert.IsFalse(world.Raycast(from, (stone.transform.position - from).normalized,
                Vector3.Distance(from, stone.transform.position) - stone.Radius, out _), "taş çukurda kalmamalı");
            yield return Stand(game.Player.transform.position, stone.transform.position);
            yield return Shot("tas_koptu");
        }

        [Test]
        public void BrokenRockIsTakenFromTheLoad()
        {
            float share = 0.5f;
            double kept = authority.BreakOff(0, 0.2, ref share, new Vector3(20f, 2f, 62f), Vector3.down);
            // 0,1 m³ kayanın yarısı taşa gider.
            Assert.AreEqual(0.15, kept, 1e-6);
            Assert.AreEqual(0.05, kept * share, 1e-6);
        }

        [UnityTest]
        public IEnumerator PickUpCarryAndSell()
        {
            var stone = authority.SpawnStone(0.1f, new Vector3(-6f, 1f, 62f), Vector3.zero);
            yield return Wait(1.5f);
            Assert.Less(stone.transform.position.y, 0.6f, "taş yere düşmeli");
            yield return StandBy(stone);
            Assert.AreEqual(CarryUse.TakeStone, authority.PeekCarry(0));
            yield return Use();
            Assert.AreSame(stone, authority.HeldStone(0));
            Assert.IsTrue(authority.HandsBusy(0));
            yield return Shot("tas_elde");

            yield return Put();
            yield return Wait(1f);
            Assert.IsNull(authority.HeldStone(0));
            Assert.Less(stone.transform.position.y, 0.6f);
            yield return StandBy(stone);
            yield return Use();

            game.Player.Teleport(new Vector3(5f, 0.1f, 62.8f), 180f, 20f);
            yield return Wait();
            yield return Use();
            Assert.AreEqual(0.1f * game.Config.rock.pricePerCubicMeter, authority.Money, 1e-3);
            Assert.AreEqual(0, authority.Stones.Count);
        }

        [UnityTest]
        public IEnumerator StoneGoesIntoTheWheelbarrow()
        {
            game.GiveBarrow();
            yield return Wait(1f);
            var stone = authority.SpawnStone(0.12f, new Vector3(-6f, 1f, 62f), Vector3.zero);
            yield return Wait(1.5f);
            yield return StandBy(stone);
            yield return Use();
            var at = authority.Barrow.transform.position;
            yield return Stand(at + new Vector3(0, 0.1f, 1.8f), at);
            Assert.AreEqual(CarryUse.StowStone, authority.PeekCarry(0));
            yield return Use();
            Assert.AreEqual(0.12, authority.Barrow.Cargo.Rock, 1e-6);
            Assert.AreEqual(0, authority.Stones.Count);
            Assert.IsFalse(authority.HandsBusy(0));
        }
    }
}
