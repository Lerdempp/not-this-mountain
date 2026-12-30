using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BDY.PlayTests
{
    public class CatalogPlayTests : GameTestBase
    {
        [UnityTest]
        public IEnumerator CarryChainEndsWithABoughtWheelbarrow()
        {
            Assert.IsNull(authority.Barrow, "oyun başında araba yok");
            authority.GiveTestMoney(5000);
            for (int i = 0; i < authority.CarryChain.Count; i++)
            {
                authority.Submit(new BuyContainerRequest { playerId = 0, containerId = i });
                yield return Wait(GameAuthority.FallTime + 0.3f);
                Assert.AreEqual(1, authority.Deliveries.Count);
                var box = authority.Deliveries[0].position;
                yield return Stand(box + new Vector3(0, 0.1f, 1.8f), box);
                yield return Use();
                Assert.IsTrue(authority.ContainerOwned(i));
                if (authority.BucketOnGround) yield return Stand(authority.BucketPosition + new Vector3(0, 0.1f, 1.6f), authority.BucketPosition);
                yield return Shot($"kap{i + 1}");
            }
            Assert.IsNotNull(authority.Barrow);
            var gap = authority.Barrow.transform.position - authority.BucketPosition;
            gap.y = 0;
            Assert.Greater(gap.magnitude, 1.2f, "araba sepetin içinde belirmemeli");
            Assert.IsTrue(authority.HasContainer);
            Assert.AreEqual(2, authority.Bucket.Capacity, 1e-6, "sepet de takımda kalır");
            Assert.AreEqual(5000 - 30 - 400 - 2000, authority.Money, 1e-6);
            yield return Wait(1f);
            Assert.IsFalse(authority.Barrow.Tipped);

            authority.Reset();
            yield return Wait();
            Assert.IsNull(authority.Barrow);
            Assert.IsFalse(authority.HasContainer);
        }
    }
}
