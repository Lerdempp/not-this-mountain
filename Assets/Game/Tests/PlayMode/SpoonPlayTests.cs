using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BDY.PlayTests
{
    public class SpoonPlayTests : GameTestBase
    {
        [UnityTest]
        public IEnumerator SpoonIsBoughtNotGiven()
        {
            yield return Stand(SellPoint.Position + new Vector3(0, 0.1f, 2f), SellPoint.Position);
            authority.Load(0, 0).Add(0.03, 0);
            yield return Use();
            Assert.AreEqual(0, authority.Deliveries.Count, "satış hediye getirmez");

            float price = game.Config.tools[1].price;
            Assert.Greater(price, 0);
            authority.Submit(new BuyRequest { playerId = 0, toolId = 1 });
            yield return Wait();
            Assert.IsFalse(authority.Ordered(0, 1), "para yetmeden sipariş olmaz");

            authority.GiveTestMoney(price);
            double before = authority.Money;
            authority.Submit(new BuyRequest { playerId = 0, toolId = 1 });
            yield return Wait();
            Assert.IsTrue(authority.Ordered(0, 1));
            Assert.AreEqual(before - price, authority.Money, 1e-6);
        }
    }
}
