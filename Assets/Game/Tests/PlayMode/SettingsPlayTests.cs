using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BDY.PlayTests
{
    public class SettingsPlayTests : GameTestBase
    {
        [UnityTest]
        public IEnumerator FrameLimitIsRemembered()
        {
            int before = game.Settings.FrameLimit;   // oyuncunun kendi seçimi geri konur
            try
            {
                foreach (int limit in new[] { 90, Settings.Unlimited })
                {
                    game.Settings.SetFrameLimit(limit);
                    Assert.AreEqual(limit, Application.targetFrameRate);
                    Application.targetFrameRate = 30;
                    yield return Open();   // sahne baştan: oyunu kapatıp açmak gibi
                    Assert.AreEqual(limit, game.Settings.FrameLimit);
                    Assert.AreEqual(limit, Application.targetFrameRate);
                }
            }
            finally
            {
                game.Settings.SetFrameLimit(before);
            }
        }
    }
}
