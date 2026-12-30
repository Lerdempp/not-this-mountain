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
                bool here = math.abs(Top(x, z) - world.hill.Height(x, z)) < 0.3f;
                bool there = math.abs(Top(x + step, z) - world.hill.Height(x + step, z)) < 0.3f;
                if (here && there) continue;
                // Bir ucu kıpırdamamış dik sırtta ölçülen eğim kayan kumun değil, sırtındır.
                float natural = math.abs(world.hill.Height(x + step, z) - world.hill.Height(x, z)) / step;
                if ((here || there) && math.degrees(math.atan(natural)) >= 38f) continue;
                float slope = math.abs(Top(x + step, z) - Top(x, z)) / step;
                Assert.That(math.degrees(math.atan(slope)), Is.LessThan(38f), $"({x}, {z})");
            }
        }

        [Test]
        public void CatchUpStepsConserveAndSettle()
        {
            for (int i = 0; i < 12; i++) Dig(new float3(12f, Top(12f, 34f), 34f), 4f);
            int ticks = 0;
            while (world.active.Count > 0 && ticks < 1000)
            {
                world.ScheduleSand(VoxelWorld.StepSeconds * VoxelWorld.MaxCatchUp, VoxelWorld.MaxCatchUp);
                world.CompleteSand();
                ticks++;
            }
            // Tek tek atılan adımlarla aynı sürede durulur: donma süresi atılan adımı sayar.
            Assert.That(ticks, Is.LessThan(2000 / VoxelWorld.MaxCatchUp), "kum durulmalı");
            Assert.That(world.ConservationError(), Is.Zero);
            for (float x = 8f; x <= 14f; x += 0.5f)
            {
                float slope = math.abs(Top(x + 2f, 34f) - Top(x, 34f)) / 2f;
                Assert.That(math.degrees(math.atan(slope)), Is.LessThan(38f), $"x {x}");
            }
        }

        [Test]
        public unsafe void SettledSandIsFullyShown()
        {
            // Küçük değişimler biriktirilip toplu gösterilir; kum durunca gösterilmemiş hiçbir şey kalmamalı.
            var access = world.access;
            var shown = new ulong[access.chunks.Length];
            ulong Look(int ci)
            {
                var h = access.chunks[ci];
                // Belleğe açılan ama içeriği değişmeyen chunk aynı görünür.
                byte same = h.state == ChunkState.Solid ? (byte)255 : (byte)0;
                ulong hash = 14695981039346656037UL;
                for (int i = 0; i < VoxelAccess.Volume; i++) hash = (hash ^ (h.state == ChunkState.Stored ? h.fill[i] : same)) * 1099511628211UL;
                return hash;
            }
            for (int i = 0; i < 8; i++) Dig(new float3(12f, Top(12f, 34f), 34f), 4f);
            for (int ci = 0; ci < shown.Length; ci++) shown[ci] = Look(ci);
            world.dirty.Clear();
            for (int ticks = 0; world.active.Count > 0 && ticks < 2000; ticks++)
            {
                world.TickSand();
                foreach (int ci in world.flowDirty) shown[ci] = Look(ci);
                foreach (int ci in world.dirty) shown[ci] = Look(ci);
                world.flowDirty.Clear();
                world.dirty.Clear();
            }
            world.TickSand();
            foreach (int ci in world.flowDirty) shown[ci] = Look(ci);
            Assert.That(world.active.Count, Is.Zero, "kum durulmalı");
            for (int ci = 0; ci < shown.Length; ci++) Assert.That(Look(ci), Is.EqualTo(shown[ci]), $"chunk {ci} eski görünüyor");
        }

        [Test]
        public void SnapshotKeepsEveryVoxelAcrossSaves()
        {
            // İkinci kayıt yalnız değişenleri yeniden sıkıştırır; arada değişen hiçbir şey eski kalmamalı.
            for (int round = 0; round < 3; round++)
            {
                Dig(Surface(8f + round * 6f, 36f), 60f);
                for (int i = 0; i < 20; i++) world.TickSand();

                var data = new System.IO.MemoryStream();
                using (var writer = new System.IO.BinaryWriter(data, System.Text.Encoding.UTF8, true)) world.Snapshot().Write(writer);
                data.Position = 0;
                using var copy = new VoxelWorld(Voxel, 30f, 34f);
                copy.Read(new System.IO.BinaryReader(data));

                Assert.That(copy.RemovedUnits, Is.EqualTo(world.RemovedUnits));
                var size = world.access.VoxelDims;
                int different = 0;
                for (int y = 0; y < size.y; y++)
                for (int z = 0; z < size.z; z++)
                for (int x = 0; x < size.x; x++)
                {
                    var g = new int3(x, y, z);
                    int ci = world.access.ChunkIndex(g >> 5);
                    if (world.access.chunks[ci].state != ChunkState.Stored) continue;
                    world.access.ReadForMesh(g, out byte fill, out byte mat);
                    copy.access.ReadForMesh(g, out byte copyFill, out byte copyMat);
                    // Kopyada hiç açılmamış dolu chunk için malzeme bilinmez, doluluk bilinir.
                    bool opened = copy.access.chunks[ci].state == ChunkState.Stored;
                    if (fill != copyFill || opened && mat != copyMat) different++;
                }
                Assert.That(different, Is.Zero, $"{round + 1}. kayıt");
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
        public void SandPoursIntoCavityInsteadOfDropping()
        {
            var roof = Surface(12f, 34f);
            var hollow = roof - new float3(0, 2.5f, 0);
            Dig(hollow, 8f);
            Assert.That(world.Density(hollow), Is.LessThan(0.5f), "oyuk açılmalı");
            float before = Top(12f, 34f);

            world.TickSand();
            Assert.That(Top(12f, 34f), Is.GreaterThan(before - 0.2f), "üst bir anda inmemeli");
            Assert.That(world.Density(hollow), Is.LessThan(0.5f), "oyuk bir anda dolmamalı");

            for (int i = 0; i < 20; i++) world.TickSand();
            Assert.That(Top(12f, 34f), Is.LessThan(before - 0.1f), "üst yavaş yavaş inmeli");

            Assert.That(Settle(2000), Is.LessThan(2000));
            Assert.That(world.Density(hollow), Is.GreaterThanOrEqualTo(0.5f), "oyuk dolmalı");
            Assert.That(world.ConservationError(), Is.Zero);
        }

        [Test]
        public void SandStrikeLeavesRockAlone()
        {
            world.hill.Rock(3, out var center, out var radius);
            var under = center - new float3(0, radius.y, 0);
            int before = RockVoxels(3);
            // Oyundaki gibi: açıktaki kayaya yukarıdan ışın atılır.
            world.hill.Rock(0, out var bare, out var size);
            var down = new float3(0, -1, 0);
            Assert.That(world.Raycast(bare + new float3(0, size.y + 4f, 0), down, 10f, out var hit), Is.True);
            Assert.That(world.IsRock(hit + down * (Voxel * 0.5f)), Is.True);
            Assert.That(world.IsRock(Surface(12f, 34f) - new float3(0, 0.3f, 0)), Is.False);
            double removed = world.Dig(under, new float3(0, 1, 0), 1f, 2f, 6f, 0f, out float share);
            Assert.That(removed, Is.GreaterThan(0.5), "yanındaki kum kazılmalı");
            Assert.That(share, Is.Zero);
            Assert.That(RockVoxels(3), Is.EqualTo(before), "kayadan bir şey eksilmemeli");
            Assert.That(world.ConservationError(), Is.Zero);
        }

        [Test]
        public void PouringIsQuick()
        {
            var hollow = Surface(12f, 34f) - new float3(0, 2.5f, 0);
            Dig(hollow, 8f);
            int ticks = 0;
            float before = 0;
            for (; ticks < 45; ticks++) world.TickSand();
            before = world.Density(hollow);
            Assert.That(before, Is.GreaterThanOrEqualTo(0.5f), "0,75 saniyede oyuk dolmuş olmalı");
        }

        int RockVoxels(int rock, byte material = VoxelMaterial.Rock)
        {
            world.hill.Rock(rock, out var center, out var radius);
            var access = world.access;
            int3 min = (int3)math.floor((center - radius - access.origin) / access.voxel);
            int3 max = (int3)math.ceil((center + radius - access.origin) / access.voxel);
            int count = 0;
            for (int x = min.x; x <= max.x; x++)
            for (int y = min.y; y <= max.y; y++)
            for (int z = min.z; z <= max.z; z++)
            {
                access.ReadForMesh(new int3(x, y, z), out byte fill, out byte mat);
                if (fill > 0 && mat == material) count++;
            }
            return count;
        }

        [Test]
        public void UntouchedRocksStayPut()
        {
            var before = new int[HillShape.RockCount];
            world.WakeAll();
            Settle(600);
            for (int i = 0; i < before.Length; i++) before[i] = RockVoxels(i);
            world.CheckRocks(int3.zero, world.access.VoxelDims - 1);
            world.WakeAll();
            Settle(600);
            for (int i = 0; i < before.Length; i++) Assert.That(RockVoxels(i), Is.EqualTo(before[i]), $"kaya {i} yerinde kalmalı");
        }

        [Test]
        public void UndercutRockBreaksFreeWhole()
        {
            // 3 numaralı kaya gömülüdür; altına tabanından geniş, basık bir oyuk açılır.
            world.hill.Rock(3, out var center, out var radius);
            int before = RockVoxels(3);
            Assert.That(before, Is.GreaterThan(0));
            var under = center - new float3(0, radius.y + 1f, 0);
            // Aşağı bakan fırçada eksenler: x, z, düşey.
            world.Dig(under, new float3(0, -1, 0), new float3(1.6f, 1.4f, 0.5f), 2f, 500f, 1f, out _);

            Assert.That(Settle(3000), Is.LessThan(3000), "kum durulmalı");
            Assert.That(RockVoxels(3), Is.LessThan(before / 20), "havada kaya kalmamalı");
            Assert.That(world.fallen.Count, Is.GreaterThan(0), "kaya obje olarak kopmalı");
            Assert.That(RockVoxels(3, VoxelMaterial.Rubble), Is.LessThan(before / 20), "kaya kum gibi ufalanmamalı");
            long kept = 0;
            foreach (var rock in world.fallen)
            {
                kept += rock.grid.Units();
                rock.grid.Dispose();
            }
            Assert.That(kept, Is.EqualTo(world.DetachedUnits));
            Assert.That(kept * world.UnitVolume, Is.GreaterThan(20.0), "iri parça kalmalı");
            Assert.That(world.ConservationError(), Is.Zero);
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
