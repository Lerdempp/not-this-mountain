using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BDY.PlayTests
{
    public class SavePlayTests : GameTestBase
    {
        [UnityTest]
        public IEnumerator SavedGameComesBackExactly()
        {
            var path = Path.Combine(Application.temporaryCachePath, "deneme.bdy");
            authority.GiveTestMastery(0);
            authority.GiveTestMoney(1234);
            game.GiveBarrow();
            authority.Barrow.Cargo.Add(2, 0.25);
            authority.SpawnStone(0.1f, new Vector3(-6f, 1f, 62f), Vector3.zero);
            authority.Load(0, 2).Add(0.2, 0);
            var world = game.Terrain.World;
            var eye = game.Player.transform.position + Vector3.up * 1.6f;
            authority.Submit(new DigRequest { toolId = 3, origin = eye, direction = new Vector3(0, -1f, -0.3f).normalized });
            yield return Wait(3f);

            double removed = world.RemovedVolume, money = authority.Money;
            var barrow = authority.Barrow.transform.position;
            Assert.Greater(removed, 0);
            game.Save(path, true);

            game.Rebuild(game.VoxelSize);
            yield return Wait();
            Assert.AreEqual(0, authority.Money);
            Assert.IsNull(authority.Barrow);

            Assert.IsTrue(game.Load(path));
            yield return Wait(1f);
            world = game.Terrain.World;
            Assert.AreEqual(removed, world.RemovedVolume, 1e-9);
            Assert.AreEqual(0, world.ConservationError(), "arazi kayıpsız dönmeli");
            Assert.AreEqual(money, authority.Money, 1e-6);
            Assert.IsTrue(authority.Mastered(0, 6));
            Assert.AreEqual(2, authority.Barrow.Cargo.Total, 1e-6);
            Assert.AreEqual(0.5, authority.Barrow.Cargo.Rock, 1e-6);
            Assert.Less(Vector3.Distance(barrow, authority.Barrow.transform.position), 0.3f);
            Assert.AreEqual(1, authority.Stones.Count);
            Assert.GreaterOrEqual(authority.Load(0, 2).Total, 0.2 - 1e-6);
            File.Delete(path);
        }

        [UnityTest]
        public IEnumerator DamagedSaveIsRefused()
        {
            var path = Path.Combine(Application.temporaryCachePath, "bozuk.bdy");
            File.WriteAllText(path, "bu bir kayit degil");
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Kayıt"));
            Assert.IsFalse(game.Load(path));
            yield return Wait();
            File.Delete(path);
        }
    }
}
