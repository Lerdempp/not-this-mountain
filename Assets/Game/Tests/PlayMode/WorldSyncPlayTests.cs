using System;
using System.Collections;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace BDY.PlayTests
{
    /// <summary>Ortak tepe: sahnedeki oyun bir uçta, sahnesiz ikinci bir tepe diğer uçta.</summary>
    public class WorldSyncPlayTests : GameTestBase
    {
        class Rig
        {
            public NetSession net;
            public VoxelTerrain terrain;
            public GameAuthority authority;
            public WorldSync sync;
            public Vector3 position;
        }

        Rig other;
        ushort port;

        [SetUp]
        public void PickPort() => port = (ushort)UnityEngine.Random.Range(20000, 40000);

        [UnityTearDown]
        public IEnumerator CloseAll()
        {
            Time.timeScale = 1f;
            game.Net.Leave();
            if (other != null)
            {
                other.net.Leave();
                yield return Wait(0.3f);
                UnityEngine.Object.Destroy(other.net.gameObject);
                UnityEngine.Object.Destroy(other.terrain.gameObject);
                other = null;
            }
            yield return Wait(0.3f);
        }

        Rig Create(Vector3 position)
        {
            var rig = new Rig { position = position };
            rig.net = new GameObject("Diğer oyuncu").AddComponent<NetSession>();
            rig.terrain = new GameObject("Diğer arazi").AddComponent<VoxelTerrain>();
            rig.terrain.Build(game.Config, game.VoxelSize);
            rig.authority = new GameAuthority(rig.terrain, game.Config)
            {
                PlayerPosition = _ => rig.position, PlayerYaw = _ => 0f, PlayerGrounded = _ => true, SellPosition = SellPoint.Position,
            };
            rig.net.LocalPose = () => new PlayerPose { position = rig.position };
            rig.sync = rig.net.gameObject.AddComponent<WorldSync>();
            rig.sync.Init(rig.net, rig.terrain, rig.authority, voxel =>
            {
                rig.terrain.Build(game.Config, voxel);
                rig.authority.Reset();
            }, () => { });
            return rig;
        }

        static IEnumerator Until(Func<bool> done, string what, float seconds = 20f)
        {
            for (float until = Time.realtimeSinceStartup + seconds; !done() && Time.realtimeSinceStartup < until;) yield return null;
            Assert.IsTrue(done(), what);
        }

        /// <summary>Yamacın yüzeyine nişan alan istek.</summary>
        static DigRequest Aim(VoxelTerrain terrain, float x, float z, int tool, out Vector3 stand)
        {
            var ground = new Vector3(x, terrain.World.hill.Height(x, z), z);
            stand = ground + new Vector3(0, 0.1f, 1.2f);
            var eye = stand + Vector3.up * 1.6f;
            return new DigRequest { playerId = 0, toolId = tool, origin = eye, direction = (ground - eye).normalized };
        }

        IEnumerator Same(VoxelWorld host, Func<VoxelWorld> guest)
        {
            // Kum akarken bir an dondurulur: yarım kalmış akış da iki tarafta aynı olmalı.
            Time.timeScale = 0f;
            yield return Until(() => !host.HasUnsent && guest().Checksum() == host.Checksum(), "iki tepe birebir aynı olmalı", 8f);
            Time.timeScale = 1f;
            Assert.AreEqual(host.RemovedUnits, guest().RemovedUnits);
        }

        [UnityTest]
        public IEnumerator GuestSharesTheHill()
        {
            var world = game.Terrain.World;
            // Misafir gelmeden kazılanlar da gitmeli.
            authority.Submit(Aim(game.Terrain, 0, 40, GameAuthority.DoomToolId, out _));
            yield return Wait(0.5f);
            Assert.Greater(world.RemovedUnits, 0);

            other = Create(new Vector3(5, 1, 50));
            game.Net.HostLocal(port);
            other.net.JoinLocal(port);
            // Kum akarken girilir: o sırada değişenler de sırayla gelir.
            yield return Until(() => other.sync.Ready, "tepe gelmeli");
            yield return Same(world, () => other.terrain.World);
            Debug.Log($"[ağ] ilk tepe {game.Sync.SentBytes / 1024} KB");

            // Ev sahibi kazar.
            long before = game.Sync.SentBytes;
            for (int i = 0; i < 6; i++)
            {
                authority.Submit(Aim(game.Terrain, -6 + i * 2, 36, GameAuthority.DoomToolId, out _));
                yield return Wait(1.1f);
            }
            yield return Same(world, () => other.terrain.World);
            Debug.Log($"[ağ] altı Kıyamet vuruşu {(game.Sync.SentBytes - before) / 1024} KB");
            Assert.Greater(other.terrain.World.RemovedPercent, 0);
        }

        [UnityTest]
        public IEnumerator GuestDigsThroughTheHost()
        {
            var world = game.Terrain.World;
            other = Create(Vector3.zero);
            var request = Aim(other.terrain, -2, 44, 0, out other.position);
            game.Net.HostLocal(port);
            other.net.JoinLocal(port);
            yield return Until(() => other.sync.Ready && game.Net.Players[other.net.LocalId].placed, "tepe gelmeli");

            int seen = 0, mine = 0;
            authority.Dug += r => { if (r.request.playerId == (int)other.net.LocalId) seen++; };
            other.authority.Dug += r => { if (r.request.playerId == 0) mine++; };
            other.authority.Submit(request);
            yield return Until(() => mine == 1, "vuruş onaylanmalı");
            Assert.AreEqual(1, seen, "ev sahibi arkadaşının vuruşunu duymalı");
            var load = other.authority.Load(0, 0);
            Assert.AreEqual(0, load.Rock, "bu test kumda yapılmalı");
            Assert.AreEqual(world.RemovedVolume, load.Total, 1e-6, "kazılan, misafirin eline dolmalı");
            Assert.AreEqual(0, authority.Load(0, 0).Total, "ev sahibinin eli boş kalmalı");
            yield return Same(world, () => other.terrain.World);

            // Uzaktan kazılamaz: istek oyuncunun yanından gelmeli.
            long removed = world.RemovedUnits;
            other.position += Vector3.right * 20f;
            yield return Wait(0.4f);
            other.authority.Submit(request);
            yield return Wait(0.6f);
            Assert.AreEqual(removed, world.RemovedUnits);

            // Ev sahibi tepeyi sıfırlarsa misafirinki de sıfırlanır.
            game.Rebuild(game.VoxelSize);
            yield return Until(() => other.terrain.World.RemovedUnits == 0 && other.sync.Ready, "sıfırlanan tepe gelmeli");
            yield return Same(game.Terrain.World, () => other.terrain.World);
        }

        [UnityTest]
        public IEnumerator BouldersRollOnTheGuestToo()
        {
            other = Create(new Vector3(5, 1, 50));
            game.Net.HostLocal(port);
            other.net.JoinLocal(port);
            yield return Until(() => other.sync.Ready, "tepe gelmeli");

            var grid = new RockGrid(new int3(10, 10, 10));
            for (int i = 0; i < grid.fill.Length; i++) grid.fill[i] = 255;
            var rock = authority.AddBoulder(grid, new Vector3(0, game.Terrain.World.hill.Height(0, 40) + 1.5f, 40), Quaternion.identity);
            var started = rock.Body.position;
            yield return Until(() =>
            {
                // Aynı sahnedeki iki kopya birbirine çarpmasın.
                foreach (var copy in other.authority.Boulders) copy.Shape.enabled = false;
                return other.authority.Boulders.Count == 1;
            }, "kaya misafirde de görünmeli");
            yield return Until(() => rock.Body.IsSleeping(), "kaya durmalı", 30f);
            yield return Wait(1f);
            var shown = other.authority.Boulders[0];
            Assert.Greater(Vector3.Distance(started, rock.Body.position), 0.5f);
            Assert.Less(Vector3.Distance(shown.transform.position, rock.Body.position), 0.05f, "aynı yerde durmalı");
            Assert.Less(Quaternion.Angle(shown.transform.rotation, rock.Body.rotation), 2f);
            yield return Same(game.Terrain.World, () => other.terrain.World);

            game.Rebuild(game.VoxelSize);
            yield return Until(() => other.authority.Boulders.Count == 0, "sıfırlanınca kaya da gitmeli");
        }

        [UnityTest]
        public IEnumerator GuestReturnsToOwnHill()
        {
            // Misafirin kendi tepesi kazılmış.
            authority.Submit(Aim(game.Terrain, 0, 40, GameAuthority.DoomToolId, out _));
            authority.GiveTestMoney(123);
            yield return Wait(1f);
            long own = game.Terrain.World.RemovedUnits;
            Assert.Greater(own, 0);

            other = Create(new Vector3(0, 1, 50));
            other.authority.Submit(Aim(other.terrain, 8, 38, GameAuthority.DoomToolId, out _));
            yield return Wait(0.5f);
            other.net.HostLocal(port);
            game.Net.JoinLocal(port);
            yield return Until(() => game.Sync.Ready, "tepe gelmeli");
            yield return Same(other.terrain.World, () => game.Terrain.World);
            Assert.IsTrue(game.Visiting);
            Assert.AreNotEqual(own, game.Terrain.World.RemovedUnits);
            Assert.AreEqual(0, authority.Money, "odaya kendi kasasıyla girilmez");

            game.Net.Leave();
            yield return Until(() => !game.Visiting, "kendi tepesine dönmeli");
            Assert.AreEqual(own, game.Terrain.World.RemovedUnits, "kendi tepesi aynen durmalı");
            Assert.AreEqual(123, authority.Money);
        }
    }
}
