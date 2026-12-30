using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace BDY.PlayTests
{
    public class BoulderPlayTests : GameTestBase
    {
        /// <summary>Kazıyı yetkilinin çalıştığı güvenli anda yapar.</summary>
        IEnumerator DigNow(float3 at, float3 axes, float volume)
        {
            bool done = false;
            void Once()
            {
                if (done) return;
                done = true;
                game.Terrain.World.Dig(at, new float3(0, -1, 0), axes, 2f, volume, 1f, out _);
            }
            game.Terrain.Simulating += Once;
            while (!done) yield return null;
            game.Terrain.Simulating -= Once;
        }

        /// <summary>Küre biçimli kaya objesi.</summary>
        Boulder Ball(Vector3 centre, float radius)
        {
            var world = game.Terrain.World;
            float voxel = world.access.voxel;
            int half = Mathf.CeilToInt(radius / voxel) + RockGrid.Padding;
            var grid = new RockGrid(half * 2);
            for (int i = 0; i < grid.fill.Length; i++)
            {
                float distance = math.length((float3)grid.Coord(i) + 0.5f - half) * voxel;
                grid.fill[i] = (byte)(math.saturate(0.5f + (radius - distance) / voxel) * 255f);
            }
            world.AddDetached(grid.Units());
            return authority.AddBoulder(grid, centre - Vector3.one * (half * voxel), Quaternion.identity);
        }

        [UnityTest]
        public IEnumerator UndercutRockFallsAsOnePiece()
        {
            var world = game.Terrain.World;
            world.hill.Rock(0, out var center, out var radius);
            var outward = math.normalize(new float3(center.x, 0, center.z));
            yield return DigNow(center - new float3(0, radius.y + 0.8f, 0) + outward * 0.5f, new float3(1.5f, 1.4f, 0.7f), 160f);
            // Koptuğu karede ölçmeye başla: oyuğa bir saniyede iniyor.
            for (float until = Time.time + 1f; authority.Boulders.Count == 0 && Time.time < until;) yield return null;
            Assert.That(authority.Boulders.Count, Is.GreaterThan(0), "kaya obje olarak kopmalı");
            var boulder = authority.Boulders.OrderByDescending(b => b.Volume).First();
            float volume = boulder.Volume;
            var from = boulder.Body.position;
            yield return Wait(6f);
            boulder = authority.Boulders.OrderByDescending(b => b.Volume).First();
            Assert.That(volume, Is.GreaterThan(20f), "iri parça olmalı");
            Assert.That(boulder.Volume, Is.GreaterThan(volume * 0.3f), "kaya ufalanıp gitmemeli");
            Assert.That(Vector3.Distance(from, boulder.Body.position), Is.GreaterThan(1f), "düşmeli");
            Assert.That(boulder.Body.position.y, Is.GreaterThan(-1f), "zeminin altına geçmemeli");
            Assert.That(world.ConservationError(), Is.Zero);
        }

        [UnityTest]
        public IEnumerator BoulderRollsDownTheSlope()
        {
            var hill = game.Terrain.World.hill;
            float x = -14f, z = 30f;
            var start = new Vector3(x, hill.Height(x, z) + 1.6f, z);
            var boulder = Ball(start, 1f);
            yield return Stand(new Vector3(-24f, hill.Height(-24f, 48f) + 0.2f, 48f), start + Vector3.down * 3f);
            float began = Time.time;
            int i = 0;
            foreach (float at in new[] { 0.5f, 2f, 4f, 7f })
            {
                while (Time.time - began < at) yield return null;
                yield return Shot($"yuvarlanma_{i++}");
                Debug.Log($"PERF yuvarlanma t={at}: konum {boulder.Body.position} hiz {boulder.Body.linearVelocity.magnitude:0.0} " +
                          $"donus {boulder.Body.angularVelocity.magnitude:0.0} zemin {hill.Height(boulder.Body.position.x, boulder.Body.position.z):0.0}");
            }
            var moved = boulder.Body.position - start;
            moved.y = 0;
            Assert.That(moved.magnitude, Is.GreaterThan(4f), "yamaçta yuvarlanmalı");
            Assert.That(boulder.Body.position.y, Is.GreaterThan(-0.5f));
        }


        [UnityTest]
        public IEnumerator SleepingBoulderWakesOnlyWhenItsGroundChanges()
        {
            var world = game.Terrain.World;
            var top = new Vector3(0, world.hill.Height(0, 0), 0);
            var boulder = Ball(top + Vector3.up * 1.1f, 1f);
            yield return Wait(2f);
            for (float until = Time.time + 25f; world.AwakeChunks > 0 && Time.time < until;) yield return null;
            yield return Wait(1f);
            boulder.Body.Sleep();
            for (float until = Time.time + 1.5f; Time.time < until;)
            {
                yield return null;
                Assert.That(boulder.Body.IsSleeping(), Is.True, "zemin değişmeden uyanmamalı");
            }
            float height = boulder.Body.position.y;
            yield return DigNow((float3)boulder.Body.position - new float3(0, 2f, 0), new float3(1.5f, 1.4f, 1.5f), 40f);
            yield return Wait(4f);
            Assert.That(boulder.Body.position.y, Is.LessThan(height - 0.5f), "altı kazılınca düşmeli");
        }

        [UnityTest]
        public IEnumerator BoulderCanBeDug()
        {
            authority.GrantAll(0);
            var boulder = Ball(new Vector3(-12f, 1.2f, 66f), 1f);
            yield return Wait(1f);
            float volume = boulder.Volume;
            long extra = boulder.Grid.Units();   // testte yoktan var edilen kaya
            long removed = game.Terrain.World.RemovedUnits;
            var at = boulder.Body.position;
            for (int i = 0; i < 3; i++)
            {
                authority.Submit(new DigRequest { playerId = 0, toolId = 2, origin = at + new Vector3(0, 0, 2.5f), direction = Vector3.back });
                yield return Wait(1.5f);
            }
            Assert.That(boulder.Volume, Is.LessThan(volume - 0.05f), "kayadan parça kopmalı");
            Assert.That(game.Terrain.World.RemovedUnits, Is.GreaterThan(removed));
            Assert.That(authority.Load(0, 2).Rock, Is.GreaterThan(0));
            Assert.That(game.Terrain.World.ConservationError(), Is.EqualTo(-extra));
        }

        [UnityTest]
        public IEnumerator HighFallBreaksIntoBigPieces()
        {
            var boulder = Ball(new Vector3(-14f, 16f, 70f), 1.6f);
            long units = boulder.Grid.Units();
            yield return Wait(4f);
            Assert.That(authority.Boulders.Count, Is.InRange(2, 9), "iri parçalara ayrılmalı");
            Assert.That(authority.Boulders.Sum(b => b.Grid.Units()), Is.EqualTo(units).Within(units / 50), "hacim korunmalı");
            Assert.That(authority.Boulders.Max(b => b.Volume), Is.GreaterThan(2f));
        }

        [UnityTest]
        public IEnumerator LowFallStaysWhole()
        {
            Ball(new Vector3(-14f, 3.5f, 70f), 1.6f);
            yield return Wait(3f);
            Assert.That(authority.Boulders.Count, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator BoulderSurvivesSaveAndLoad()
        {
            var boulder = Ball(new Vector3(-12f, 1.2f, 66f), 1f);
            yield return Wait(2f);
            float volume = boulder.Volume;
            long extra = boulder.Grid.Units();
            var at = boulder.Body.position;
            var path = Path.Combine(Application.temporaryCachePath, "kaya-testi.bdy");
            game.Save(path, true);
            game.Rebuild(game.VoxelSize);
            Assert.That(authority.Boulders.Count, Is.Zero);
            Assert.That(game.Load(path), Is.True);
            yield return Wait(1f);
            Assert.That(authority.Boulders.Count, Is.EqualTo(1));
            Assert.That(authority.Boulders[0].Volume, Is.EqualTo(volume).Within(0.01f));
            Assert.That(Vector3.Distance(authority.Boulders[0].Body.position, at), Is.LessThan(0.5f));
            Assert.That(game.Terrain.World.ConservationError(), Is.EqualTo(-extra));
            File.Delete(path);
        }
    }
}
