using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BDY.PlayTests
{
    /// <summary>Aşama 2 ilerlemesi: her alet katalogdan alınır, kazar ve geliştirilir.</summary>
    public class ProgressionPlayTests : GameTestBase
    {
        IEnumerator Order(int tool)
        {
            authority.Submit(new BuyRequest { playerId = 0, toolId = tool });
            yield return Wait(GameAuthority.FallTime + 0.3f);
            Assert.AreEqual(1, authority.Deliveries.Count, "kutu düşmedi: " + authority.Tool(tool).displayName);
            var box = authority.Deliveries[0].position;
            yield return Stand(box + new Vector3(0, 0.1f, 1.8f), box);
            yield return Use();
            Assert.IsTrue(authority.Owns(0, tool), authority.Tool(tool).displayName);
        }

        [UnityTest]
        public IEnumerator EveryBoughtToolDigsItsOwnVolume()
        {
            authority.GiveTestMoney(10000000);
            var world = game.Terrain.World;
            // Kaşığı patron yollar; küreğin ve sonrasının fiyatı vardır.
            for (int i = 2; i < game.Config.tools.Length; i++)
            {
                var tool = authority.Tool(i);
                Assert.Greater(tool.price, authority.Tool(i - 1).price, "fiyatlar artmalı: " + tool.displayName);
                double before = authority.Money;
                yield return Order(i);
                Assert.AreEqual(before - tool.price, authority.Money, 1e-3);

                // Güney yamacı: her alet biraz yana kazar ki öncekinin çukuruna denk gelmesin.
                float x = -12f + 4.5f * (i - 2);
                var at = new Vector3(x, world.hill.Height(x, 14f) + 0.3f, 14f);
                yield return Stand(at, new Vector3(x, world.hill.Height(x, 12.5f), 12.5f));
                authority.Load(0, i).Empty();
                double start = world.RemovedVolume;
                var eye = game.Player.Eye.transform;
                authority.Submit(new DigRequest { playerId = 0, toolId = i, origin = eye.position, direction = eye.forward });
                yield return Wait();
                double dug = world.RemovedVolume - start;
                Assert.Greater(dug, tool.VolumePerHit(default) * 0.6f, tool.displayName + " az kazdı");
                Assert.Less(dug, tool.VolumePerHit(default) * 1.1f, tool.displayName + " fazla kazdı");
                Assert.Greater(authority.Load(0, i).Total, 0, tool.displayName + " yük almadı");
            }
            Assert.AreEqual(0, world.ConservationError());
        }

        [UnityTest]
        public IEnumerator UpgradesReachTheTableRateAndGrowCarry()
        {
            authority.GiveTestMoney(100000000);
            for (int i = 0; i < game.Config.tools.Length; i++)
            {
                if (i > 0) authority.GrantAll(0);
                var tool = authority.Tool(i);
                float carry = (float)authority.Load(0, i).Capacity;
                Assert.AreEqual(tool.baseRate, tool.Rate(authority.Levels(0, i)), tool.baseRate * 0.01f, tool.displayName);
                for (int level = 0; level < ToolDefinition.MaxLevel; level++)
                    foreach (UpgradeTrack track in System.Enum.GetValues(typeof(UpgradeTrack)))
                        authority.Submit(new UpgradeRequest { playerId = 0, toolId = i, track = track });
                yield return Wait();
                Assert.AreEqual(UpgradeLevels.Max, authority.Levels(0, i), tool.displayName);
                Assert.AreEqual(tool.maxRate, tool.Rate(authority.Levels(0, i)), tool.maxRate * 0.01f, tool.displayName);
                Assert.Greater(authority.Load(0, i).Capacity, carry * 1.5f, tool.displayName + " taşıma büyümedi");
            }
        }

        [UnityTest]
        public IEnumerator ToolLooksChangeWithUpgrades()
        {
            authority.GrantAll(0);
            var at = game.Player.transform.position;
            for (int i = 0; i < game.Config.tools.Length; i++)
            {
                game.User.Equip(i);
                yield return Wait();
                int plain = game.User.Model.childCount;
                yield return Shot($"alet{i + 1}_sade");
                authority.GiveTestMoney(100000000);
                for (int level = 0; level < ToolDefinition.MaxLevel; level++)
                    authority.Submit(new UpgradeRequest { playerId = 0, toolId = i, track = UpgradeTrack.Speed });
                yield return Wait();
                Assert.AreEqual(plain + ToolDefinition.MaxLevel, game.User.Model.childCount, authority.Tool(i).displayName + ": Hız bantları");
                for (int level = 0; level < ToolDefinition.MaxLevel; level++)
                {
                    authority.Submit(new UpgradeRequest { playerId = 0, toolId = i, track = UpgradeTrack.Width });
                    authority.Submit(new UpgradeRequest { playerId = 0, toolId = i, track = UpgradeTrack.Power });
                }
                yield return Wait();
                yield return Shot($"alet{i + 1}_tam");
            }
            Assert.AreEqual(at.y, game.Player.transform.position.y, 1f);
        }

        [UnityTest]
        public IEnumerator TwoHandedDigRocketDashAndGiantFling()
        {
            authority.GiveTestMastery(0);
            game.User.Equip(0);
            yield return Wait();
            Assert.IsNotNull(game.User.Model.Find("Alet"), "iki elle kazmada ikinci el görünmeli");

            // Dev kürek savurunca yakındaki taş uçar.
            var world = game.Terrain.World;
            var at = game.Player.transform.position;
            var target = new Vector3(at.x, world.hill.Height(at.x, at.z - 2f), at.z - 2f);
            yield return Stand(at, target);
            var stone = authority.SpawnStone(0.1f, target + Vector3.up * 0.5f, Vector3.zero);
            yield return Wait(1f);
            var eye = game.Player.Eye.transform;
            authority.Submit(new DigRequest { playerId = 0, toolId = 4, origin = eye.position, direction = eye.forward });
            float fastest = 0;
            for (int i = 0; i < 10; i++)
            {
                yield return null;
                fastest = Mathf.Max(fastest, stone.Body.linearVelocity.magnitude);
            }
            Assert.Greater(fastest, 3f, "taş uçmalı");

            // Roketli kürek her vuruşta ileri atar.
            yield return Wait(2f);
            game.User.Equip(5);
            yield return Stand(at + Vector3.up * 0.2f, target);
            var before = game.Player.transform.position;
            authority.Submit(new DigRequest { playerId = 0, toolId = 5, origin = eye.position, direction = eye.forward });
            yield return Wait(0.6f);
            var moved = game.Player.transform.position - before;
            moved.y = 0;
            Assert.Greater(moved.magnitude, 0.5f, "atılmalı");
        }
    }
}
