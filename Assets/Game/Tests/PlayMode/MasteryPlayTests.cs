using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BDY.PlayTests
{
    public class MasteryPlayTests : GameTestBase
    {
        [UnityTest]
        public IEnumerator OpensOnlyWhenAllTracksAreMaxed()
        {
            for (int i = 0; i < game.Config.tools.Length; i++) Assert.IsFalse(authority.Mastered(0, i));
            authority.GiveTestMastery(0);
            yield return Wait();
            for (int i = 0; i < game.Config.tools.Length; i++)
            {
                var tool = authority.Tool(i);
                Assert.IsTrue(authority.Mastered(0, i), tool.displayName);
                Assert.IsNotEmpty(tool.masteryName);
                Assert.AreEqual(tool.Interval(UpgradeLevels.Max) * tool.masteryInterval, authority.Interval(0, i), 1e-5);
                Assert.AreEqual(tool.Carry(UpgradeLevels.Max) * tool.masteryVolume, authority.Load(0, i).Capacity, 1e-3);
            }
        }

        [UnityTest]
        public IEnumerator SlamIsOncePerJumpAndChargeIsBigger()
        {
            authority.GiveTestMastery(0);
            bool grounded = false;
            authority.PlayerGrounded = _ => grounded;
            Assert.IsTrue(authority.CanSlam(0, 3));
            Assert.IsFalse(authority.CanSlam(0, 2), "yalnız çelik kürek saplar");

            var at = game.Player.transform.position;
            var eye = at + Vector3.up * 1.6f;
            var down = new Vector3(0, -1f, 0.5f).normalized;
            var world = game.Terrain.World;

            authority.Submit(new DigRequest { playerId = 0, toolId = 3, origin = eye, direction = down });
            yield return Wait();
            double slam = world.RemovedVolume;
            Assert.Greater(slam, authority.Tool(3).VolumePerHit(UpgradeLevels.Max) * 1.5);
            Assert.IsFalse(authority.CanSlam(0, 3), "aynı zıplayışta ikinci kez olmaz");
            grounded = true;
            authority.CanSlam(0, 3);
            grounded = false;
            Assert.IsTrue(authority.CanSlam(0, 3));
        }
    }
}
