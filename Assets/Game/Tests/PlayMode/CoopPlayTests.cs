using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BDY.PlayTests
{
    /// <summary>Ev sahibi ve misafirler aynı bilgisayarda, gerçek ağ katmanıyla bağlanır (Steam olmadan).</summary>
    public class CoopPlayTests : GameTestBase
    {
        readonly List<NetSession> guests = new List<NetSession>();
        ushort port;

        [SetUp]
        public void PickPort() => port = (ushort)UnityEngine.Random.Range(20000, 40000);

        [UnityTearDown]
        public IEnumerator CloseAll()
        {
            foreach (var guest in guests) if (guest != null) guest.Leave();
            game.Net.Leave();
            yield return Wait(0.3f);
            foreach (var guest in guests) if (guest != null) UnityEngine.Object.Destroy(guest.gameObject);
            guests.Clear();
            yield return null;
        }

        NetSession Guest(Vector3 at, int tool)
        {
            var guest = new GameObject("Misafir").AddComponent<NetSession>();
            guest.LocalPose = () => new PlayerPose { position = at, yaw = 90f, pitch = 10f, toolId = tool };
            guests.Add(guest);
            return guest;
        }

        static IEnumerator Until(Func<bool> done, string what)
        {
            for (float until = Time.realtimeSinceStartup + 10f; !done() && Time.realtimeSinceStartup < until;) yield return null;
            Assert.IsTrue(done(), what);
        }

        [UnityTest]
        public IEnumerator PlayersSeeEachOther()
        {
            var host = game.Net;
            host.HostLocal(port);
            Assert.AreEqual(NetState.Host, host.State);
            Vector3 one = new Vector3(3, 1, 60), two = new Vector3(-4, 1, 62);
            var first = Guest(one, 2);
            var second = Guest(two, 1);
            first.JoinLocal(port);
            second.JoinLocal(port);
            yield return Until(() => host.Players.Count == 3 && first.Players.Count == 3 && second.Players.Count == 3, "üç oyuncu da listede olmalı");
            Assert.AreEqual(NetState.Client, first.State);

            // Misafirler birbirini de ev sahibi üzerinden görür.
            yield return Until(() => first.Players[second.LocalId].placed && first.Players[host.LocalId].placed && host.Players[first.LocalId].placed, "konumlar gelmeli");
            Assert.Less(Vector3.Distance(two, first.Players[second.LocalId].pose.position), 0.01f);
            Assert.AreEqual(1, first.Players[second.LocalId].pose.toolId);
            Assert.Less(Vector3.Distance(game.Player.transform.position, first.Players[host.LocalId].pose.position), 0.5f);

            var view = game.GetComponent<CoopView>();
            yield return Until(() => view.Count == 2, "iki arkadaşın bedeni görünmeli");
            yield return Stand(new Vector3(0, 0.1f, 66), new Vector3(-0.5f, 1, 61));
            yield return Wait(0.5f);
            yield return Shot("arkadaslar");

            second.Leave();
            yield return Until(() => host.Players.Count == 2 && first.Players.Count == 2 && view.Count == 1, "çıkan oyuncu silinmeli");

            host.Leave();
            yield return Until(() => first.State == NetState.Offline, "oda kapanınca misafir de çıkmalı");
            Assert.IsNotEmpty(first.Status);
            Assert.AreEqual(0, first.Players.Count);
        }

        [UnityTest]
        public IEnumerator DifferentVersionIsRefusedWithReason()
        {
            game.Net.HostLocal(port);
            var old = Guest(Vector3.zero, 0);
            old.Version = "eski";
            old.JoinLocal(port);
            yield return Until(() => old.State == NetState.Offline, "eski sürüm girememeli");
            StringAssert.Contains("Sürümler farklı", old.Status);
            Assert.AreEqual(1, game.Net.Players.Count);
        }

        [UnityTest]
        public IEnumerator FifthPlayerIsRefused()
        {
            game.Net.HostLocal(port);
            for (int i = 0; i < 3; i++) Guest(Vector3.zero, 0).JoinLocal(port);
            yield return Until(() => game.Net.Players.Count == NetSession.MaxPlayers, "dört kişi girebilmeli");
            var fifth = Guest(Vector3.zero, 0);
            fifth.JoinLocal(port);
            yield return Until(() => fifth.State == NetState.Offline, "beşinci girememeli");
            StringAssert.Contains("dolu", fifth.Status);
        }

        [UnityTest]
        public IEnumerator RoomCanBeOpenedAgain()
        {
            for (int i = 0; i < 2; i++)
            {
                game.Net.HostLocal(port);
                Assert.AreEqual(NetState.Host, game.Net.State, $"{i + 1}. kuruluş");
                game.Net.Leave();
                yield return Wait(0.3f);
            }
        }

        [Test]
        public void CodeIsForgivingAboutCaseAndSpaces()
        {
            var code = SteamRoom.NewCode();
            Assert.AreEqual(SteamRoom.CodeLength, code.Length);
            Assert.AreEqual(code, SteamRoom.Clean(" " + code.Substring(0, 3).ToLowerInvariant() + "-" + code.Substring(3) + " "));
        }
    }
}
