using NUnit.Framework;
using UnityEngine;

namespace BDY.Tests
{
    public class CargoTests
    {
        static Cargo Bucket()
        {
            return new Cargo { Capacity = 0.6 };
        }

        static MaterialDefinition Material(float price)
        {
            var material = ScriptableObject.CreateInstance<MaterialDefinition>();
            material.pricePerCubicMeter = price;
            return material;
        }

        [Test]
        public void FillsUpAndReportsFull()
        {
            var cargo = Bucket();
            cargo.Add(0.3, 0);
            Assert.IsFalse(cargo.IsFull);
            Assert.AreEqual(0.3, cargo.Free, 1e-6);
            cargo.Add(cargo.Free, 0);
            Assert.IsTrue(cargo.IsFull);
        }

        [Test]
        public void PouringKeepsWhatDoesNotFit()
        {
            var from = Bucket();
            var to = Bucket();
            from.Add(0.5, 0.2);
            to.Add(0.4, 0);
            from.MoveTo(to);
            Assert.AreEqual(0.6, to.Total, 1e-6);
            Assert.AreEqual(0.3, from.Total, 1e-6);
            Assert.AreEqual(0.1, from.Rock + to.Rock, 1e-6);
        }

        [Test]
        public void SandAndRockArePricedSeparately()
        {
            var cargo = Bucket();
            cargo.Add(0.4, 0.25);
            Assert.AreEqual(0.3 * 100 + 0.1 * 300, cargo.Value(Material(100), Material(300)), 1e-6);
            cargo.Empty();
            Assert.AreEqual(0, cargo.Total);
        }
    }
}
