using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BDY.PlayTests
{
    public class WheelbarrowPlayTests : GameTestBase
    {
        Wheelbarrow Barrow => authority.Barrow;

        [UnitySetUp]
        public IEnumerator GiveBarrow()
        {
            game.GiveBarrow();
            yield return Wait();
        }

        IEnumerator StandByBarrow()
        {
            var at = Barrow.transform.position;
            yield return Stand(at + new Vector3(0, 0.1f, 1.8f), at);
        }

        [UnityTest]
        public IEnumerator RestsUprightWhereItIsParked()
        {
            yield return Wait(2f);
            Assert.IsFalse(Barrow.Tipped);
            Assert.Less(Vector3.Distance(Barrow.transform.position, SellPoint.BarrowPosition), 0.3f);
            yield return StandByBarrow();
            yield return Shot("araba_duruyor");
        }

        [UnityTest]
        public IEnumerator PourPushAndSell()
        {
            yield return Wait(1f);
            yield return StandByBarrow();
            authority.Load(0, 0).Add(0.03, 0);
            Assert.AreEqual(CarryUse.Pour, authority.PeekCarry(0));
            yield return Use();
            Assert.AreEqual(0.03, Barrow.Cargo.Total, 1e-6);
            Barrow.Cargo.Add(3, 0.1);

            yield return Use();
            Assert.IsTrue(authority.Pushing(0));
            Assert.Less(game.Player.SpeedFactor, 1f);
            game.User.AutoDig = true;
            yield return Wait(0.5f);
            game.User.AutoDig = false;
            Assert.AreEqual(0, game.Terrain.World.RemovedVolume, "araba iterken kazılamaz");

            // Yavaşça dönerek tezgâha götür.
            game.Player.Teleport(new Vector3(5f, 0.1f, 62.8f), 180f, 35f);
            yield return Wait(0.6f);
            Assert.IsTrue(authority.Pushing(0), "düzde devrilmemeli");
            yield return Shot("araba_itiliyor");
            double value = authority.SaleValue(0);
            yield return Use();
            Assert.AreEqual(value, authority.Money, 1e-6);
            Assert.Greater(value, 0);
            Assert.AreEqual(0, Barrow.Cargo.Total, 1e-6);

            yield return Put();
            yield return Wait(1f);
            Assert.IsFalse(authority.Pushing(0));
            Assert.IsFalse(Barrow.Tipped);
        }

        [UnityTest]
        public IEnumerator StopsAtTheStall()
        {
            yield return Wait(1f);
            yield return StandByBarrow();
            yield return Use();
            var forward = Vector3.back;
            game.Player.Teleport(new Vector3(5f, 0.1f, 66f), 180f, 35f);
            yield return Wait(0.5f);
            Assert.AreEqual(forward * 3f, Barrow.Constrain(forward * 3f, 0.02f), "uzakta serbest");
            game.Player.Teleport(new Vector3(5f, 0.1f, 63.5f), 180f, 35f);
            yield return Wait(0.5f);
            Assert.AreEqual(0f, Barrow.Constrain(forward * 3f, 0.02f).magnitude, 1e-4, "tezgâha dayanınca durur");
            Assert.AreEqual(-forward * 3f, Barrow.Constrain(-forward * 3f, 0.02f), "geri gidebilir");
        }

        [UnityTest]
        public IEnumerator SharpTurnSpillsAndNothingIsLost()
        {
            yield return Wait(1f);
            yield return StandByBarrow();
            yield return Use();
            Barrow.Cargo.Add(4, 0.25);

            // Koşarken keskin dönüş: her fizik adımında hem ilerle hem dön.
            var position = new Vector3(20f, 0.1f, 62f);
            game.Player.Teleport(position, 90f, 20f);
            yield return Wait(0.5f);
            float yaw = 90f;
            for (int i = 0; i < 150 && authority.Pushing(0); i++)
            {
                yaw += 4f;
                position += Quaternion.Euler(0, yaw, 0) * Vector3.forward * 0.1f;
                game.Player.Teleport(position, yaw, 20f);
                yield return new WaitForFixedUpdate();
            }
            Assert.IsFalse(authority.Pushing(0), "keskin dönüşte devrilmeli");
            yield return Wait(1.5f);
            Assert.AreEqual(1, authority.Heaps.Count);
            var heap = authority.Heaps[0];
            Assert.AreEqual(4, heap.cargo.Total + Barrow.Cargo.Total, 1e-6);
            Assert.AreEqual(1, heap.cargo.Rock, 1e-6);
            Assert.IsTrue(Barrow.Tipped, "araba yan yatmış olmalı");

            var at = Barrow.transform.position;
            yield return Stand(new Vector3(at.x, 0.1f, at.z) + new Vector3(0, 0, 2.2f), at);
            yield return Shot("araba_devrildi");

            Assert.AreEqual(CarryUse.Stand, authority.PeekCarry(0));
            yield return Use();
            yield return Wait(0.5f);
            Assert.IsFalse(Barrow.Tipped);
            Assert.AreEqual(CarryUse.Scoop, authority.PeekCarry(0));
            yield return Use();
            Assert.AreEqual(4, Barrow.Cargo.Total, 1e-6);
            Assert.AreEqual(0, authority.Heaps.Count);
        }
    }
}
