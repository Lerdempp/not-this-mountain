using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BDY.PlayTests
{
    public class GiftPlayTests : GameTestBase
    {
        [UnityTest]
        public IEnumerator SpoonArrivesOnlyAfterSomeHandSales()
        {
            yield return Stand(SellPoint.Position + new Vector3(0, 0.1f, 2f), SellPoint.Position);
            authority.Load(0, 0).Add(0.03, 0);
            yield return Use();
            Assert.Greater(authority.Money, 0);
            Assert.AreEqual(0, authority.Deliveries.Count, "ilk satışta kaşık gelmez");

            for (int i = 0; i < 100 && authority.Deliveries.Count == 0; i++)
            {
                authority.Load(0, 0).Add(0.03, 0);
                yield return Use();
            }
            Assert.AreEqual(1, authority.Deliveries.Count);
            Assert.GreaterOrEqual(authority.Money, game.Config.spoonGiftSales);
        }
    }
}
