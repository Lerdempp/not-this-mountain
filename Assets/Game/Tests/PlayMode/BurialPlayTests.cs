using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BDY.PlayTests
{
    public class BurialPlayTests : GameTestBase
    {
        [UnityTest]
        public IEnumerator BuriedPlayerReturnsToStartAndLosesOnlyTheCarriedSand()
        {
            var start = game.Player.transform.position;
            authority.GiveTestMoney(100);
            authority.Load(0, 0).Add(0.02, 0);
            yield return Wait(0.5f);
            Assert.AreEqual(0.02, authority.Load(0, 0).Total, 1e-6, "açıktayken bir şey olmaz");

            game.Player.Teleport(new Vector3(0f, 5f, 0f), 0, 0);   // tepenin içi
            yield return Wait(0.6f);
            Assert.Less(Vector3.Distance(start, game.Player.transform.position), 1f);
            Assert.AreEqual(0, authority.Load(0, 0).Total, 1e-6);
            Assert.AreEqual(100, authority.Money, 1e-6);
        }
    }
}
