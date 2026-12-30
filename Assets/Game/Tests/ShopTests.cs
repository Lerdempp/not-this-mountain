using NUnit.Framework;
using UnityEngine;

namespace BDY.Tests
{
    public class ShopTests
    {
        static ToolDefinition Tool(float price)
        {
            var tool = ScriptableObject.CreateInstance<ToolDefinition>();
            tool.price = price;
            tool.upgradePrice = 10;
            tool.upgradeGrowth = 2;
            tool.baseRate = 0.4f;
            tool.maxRate = 2.5f;
            tool.baseInterval = 0.8f;
            tool.maxInterval = 0.5f;
            tool.carryCapacity = 0.3f;
            return tool;
        }

        static ContainerDefinition Container(float price)
        {
            var container = ScriptableObject.CreateInstance<ContainerDefinition>();
            container.price = price;
            return container;
        }

        static Shop NewShop() => new Shop(new[] { Tool(0), Tool(0), Tool(500) }, new[] { Container(30), Container(400) });

        [Test]
        public void ContainersStartEmptyAndAreBoughtInOrder()
        {
            var shop = NewShop();
            Assert.AreEqual(-1, shop.Container);
            shop.Earn(1000);
            Assert.IsFalse(shop.TryOrderContainer(1), "kovadan önce sepet alınmaz");
            Assert.IsTrue(shop.TryOrderContainer(0));
            Assert.IsFalse(shop.TryOrderContainer(0));
            shop.DeliverContainer(0);
            Assert.IsTrue(shop.TryOrderContainer(1));
            Assert.AreEqual(570, shop.Money);
            Assert.AreEqual(0, shop.Container);
        }

        [Test]
        public void ToolIsOwnedOnlyAfterDelivery()
        {
            var shop = NewShop();
            Assert.IsTrue(shop.Owns(0, 0));
            Assert.IsFalse(shop.TryOrder(0, 2), "parasız sipariş olmamalı");
            shop.Earn(600);
            Assert.IsTrue(shop.TryOrder(0, 2));
            Assert.AreEqual(100, shop.Money);
            Assert.IsFalse(shop.Owns(0, 2));
            Assert.IsFalse(shop.TryOrder(0, 2), "aynı alet iki kez alınmamalı");
            shop.Deliver(0, 2);
            Assert.IsTrue(shop.Owns(0, 2));
            Assert.IsFalse(shop.Owns(1, 2), "aletler kişiseldir");
        }

        [Test]
        public void UpgradesGetDearerAndStopAtFive()
        {
            var shop = NewShop();
            shop.Earn(10000);
            for (int i = 0; i < 5; i++)
            {
                Assert.AreEqual(10 << i, shop.UpgradeCost(0, 0, UpgradeTrack.Speed));
                Assert.IsTrue(shop.TryUpgrade(0, 0, UpgradeTrack.Speed));
            }
            Assert.IsFalse(shop.TryUpgrade(0, 0, UpgradeTrack.Speed));
            Assert.AreEqual(10000 - 310, shop.Money);
            Assert.IsFalse(shop.TryUpgrade(0, 2, UpgradeTrack.Width), "sahip olunmayan alet geliştirilmez");
        }

        [Test]
        public void WidthAlsoGrowsCarryLimit()
        {
            var tool = Tool(0);
            var max = new UpgradeLevels { width = 5 };
            Assert.AreEqual(0.3f, tool.Carry(default), 1e-5f);
            Assert.AreEqual(0.3f * tool.VolumePerHit(max) / tool.VolumePerHit(default), tool.Carry(max), 1e-5f);
            Assert.Greater(tool.Carry(max), tool.VolumePerHit(max) * 0.9f);
        }
    }
}
