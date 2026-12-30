using NUnit.Framework;
using Unity.Mathematics;

namespace BDY.Tests
{
    public class VoxelWorldTests
    {
        const float Voxel = 0.25f;
        VoxelWorld world;

        [SetUp] public void Create() => world = new VoxelWorld(Voxel, 30f, 34f);
        [TearDown] public void Destroy() => world.Dispose();

        float3 Surface(float x, float z) => new float3(x, world.hill.Height(x, z), z);

        double Dig(float3 at, float volume) =>
            world.Dig(at, new float3(0, -1, 0), 1f, 2f, volume, 0.25f, out _);

        int Settle(int limit)
        {
            int ticks = 0;
            while (world.active.Count > 0 && ticks < limit) { world.TickSand(); ticks++; }
            return ticks;
        }

        float Top(float x, float z)
        {
            for (float y = world.hill.peak + 3f; y > 0; y -= 0.05f)
                if (world.Density(new float3(x, y, z)) >= 0.5f) return y;
            return 0;
        }

        [Test]
        public void DigRemovesRequestedVolume()
        {
            foreach (float volume in new[] { 0.006f, 0.32f, 20f, 500f })
            {
                double removed = Dig(Surface(15f, 30f), volume);
                Assert.That(removed, Is.EqualTo(volume).Within(volume * 0.01 + 0.0005), $"{volume} m3");
            }
            Assert.That(world.ConservationError(), Is.Zero);
        }

        [Test]
        public void SandSlidesIntoPitAndIsConserved()
        {
            var at = Surface(12f, 34f);
            for (int i = 0; i < 20; i++) Dig(Surface(12f, 34f) - new float3(0, at.y - Top(12f, 34f), 0), 3f);
            float before = Top(12f, 34f);
            long removed = world.RemovedUnits;

            int ticks = Settle(2000);

            Assert.That(Top(12f, 34f), Is.GreaterThan(before + 0.5f), "kum çukura akmalı");
            Assert.That(world.RemovedUnits, Is.EqualTo(removed), "kayma yüzdeyi değiştirmez");
            Assert.That(world.ConservationError(), Is.Zero);
            Assert.That(ticks, Is.LessThan(2000), "kum durulup uyumalı");
        }

        [Test]
        public void SettledSandRespectsRepose()
        {
            for (int i = 0; i < 12; i++) Dig(new float3(12f, Top(12f, 34f), 34f), 4f);
            Settle(2000);
            const float step = 2f;
            for (float x = 6f; x <= 18f; x += 0.5f)
            for (float z = 28f; z <= 40f; z += 0.5f)
            {
                if (world.hill.RockDistance(new float3(x, Top(x, z), z)) < 2f) continue;
                // Kazılmamış doğal sırtlar kumun açısından dik olabilir; yalnız kayan yerler ölçülür.
                if (math.abs(Top(x, z) - world.hill.Height(x, z)) < 0.3f && math.abs(Top(x + step, z) - world.hill.Height(x + step, z)) < 0.3f) continue;
                float slope = math.abs(Top(x + step, z) - Top(x, z)) / step;
                Assert.That(math.degrees(math.atan(slope)), Is.LessThan(38f), $"({x}, {z})");
            }
        }

        [Test]
        public void HugeDigSettlesWithoutFloatingSand()
        {
            for (int i = 0; i < 4; i++) Dig(Surface(8f, 36f) - new float3(0, i * 3f, 0), 500f);
            int ticks = Settle(5000);
            Assert.That(ticks, Is.LessThan(5000), "kum durulmalı");
            Assert.That(world.ConservationError(), Is.Zero);
            var access = world.access;
            int floating = 0;
            var size = access.VoxelDims;
            for (int x = 0; x < size.x; x++)
            for (int z = 0; z < size.z; z++)
            for (int y = 1; y < size.y; y++)
            {
                access.ReadForMesh(new int3(x, y, z), out byte fill, out byte mat);
                if (fill == 0 || mat != VoxelMaterial.Sand) continue;
                access.ReadForMesh(new int3(x, y - 1, z), out byte below, out byte belowMat);
                if (below < 255 && (below == 0 || belowMat == VoxelMaterial.Sand)) floating++;
            }
            Assert.That(floating, Is.Zero, "havada kum kalmamalı");
        }

        [Test]
        public void UntouchedHillIsStable()
        {
            world.WakeAll();
            double units = world.InitialUnits;
            int ticks = Settle(600);
            Assert.That(ticks, Is.LessThan(600));
            Assert.That(world.ConservationError(), Is.Zero);
            Assert.That(Top(0f, 48f), Is.EqualTo(world.hill.Height(0f, 48f)).Within(0.3f));
        }

        [Test]
        public void RockDoesNotSlide()
        {
            world.hill.Rock(1, out var center, out var radius);
            var top = center + new float3(0, radius.y - 0.2f, 0);
            Assert.That(world.Density(top), Is.GreaterThanOrEqualTo(0.5f));
            world.WakeAll();
            Settle(600);
            Assert.That(world.Density(top), Is.GreaterThanOrEqualTo(0.5f));
        }
    }
}
