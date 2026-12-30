using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BDY.PlayTests
{
    public class ContainerPlayTests : GameTestBase
    {
        Carrier Of(ContainerVisual visual) => authority.Carriers.First(c => c.Definition.visual == visual);

        [UnityTest]
        public IEnumerator BasketHoldsMoreAndSlowsTheCarrier()
        {
            var bucket = Of(ContainerVisual.Bucket);
            var basket = Of(ContainerVisual.Basket);
            Assert.Greater(basket.Cargo.Capacity, bucket.Cargo.Capacity);

            yield return Stand(basket.Position + new Vector3(0, 0.1f, 1.4f), basket.Position);
            yield return Shot("kaplar");
            yield return Use();
            Assert.AreSame(basket, authority.Held(0));
            Assert.Less(game.Player.SpeedFactor, 1f);
            yield return Put();
            Assert.IsNull(authority.Held(0));
            Assert.AreEqual(1f, game.Player.SpeedFactor);
        }

        [UnityTest]
        public IEnumerator PourTransferAndSell()
        {
            var bucket = Of(ContainerVisual.Bucket);
            var basket = Of(ContainerVisual.Basket);

            // Kürekteki kum yerdeki kovaya.
            yield return Stand(bucket.Position + new Vector3(0.5f, 0.1f, 1.2f), bucket.Position);
            game.User.Equip(2);
            authority.Load(0, 2).Add(0.3, 0);
            Assert.AreEqual(UseKind.Pour, authority.PeekUse(0).kind);
            yield return Use();
            Assert.AreEqual(0.3, bucket.Cargo.Total, 1e-6);

            // Kovayı al, sepete aktar.
            yield return Use();
            Assert.AreSame(bucket, authority.Held(0));
            yield return Stand(basket.Position + new Vector3(-0.3f, 0.1f, 1.2f), basket.Position);
            Assert.AreEqual(UseKind.Transfer, authority.PeekUse(0).kind);
            yield return Use();
            Assert.AreEqual(0.3, basket.Cargo.Total, 1e-6);
            Assert.AreEqual(0, bucket.Cargo.Total, 1e-6);
            // Kovayı sepetten uzağa bırak.
            yield return Stand(new Vector3(-8f, 0.1f, 62f), new Vector3(-12f, 0f, 62f));
            yield return Put();
            yield return Stand(basket.Position + new Vector3(0, 0.1f, 1.4f), basket.Position);
            yield return Shot("sepet_dolu");

            yield return Use();
            Assert.AreSame(basket, authority.Held(0));
            yield return Shot("sepet_elde");
            yield return Stand(new Vector3(5f, 0.1f, 62.5f), SellPoint.Position + Vector3.up);
            Assert.AreEqual(UseKind.Sell, authority.PeekUse(0).kind);
            yield return Use();
            Assert.AreEqual(0.3 * game.Config.sand.pricePerCubicMeter, authority.Money, 1e-3);
            Assert.AreEqual(0, basket.Cargo.Total, 1e-6);
        }
    }
}
