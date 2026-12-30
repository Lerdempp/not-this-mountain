using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Profiling;

namespace BDY
{
    /// <summary>
    /// Ölçüm koşusu (-benchmark). Her voxel boyutunda her aletle otomatik kazar;
    /// m³/sn hızını, kare sürelerini ve belleği rapora yazar, sonra çıkar.
    /// </summary>
    public class Benchmark : MonoBehaviour
    {
        Game game;
        readonly StringBuilder report = new StringBuilder();
        string folder;
        int errors;

        public void Init(Game game)
        {
            this.game = game;
            folder = Argument("-benchOut") ?? Path.Combine(Application.persistentDataPath, "olcum");
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += OnLog;
            StartCoroutine(Run());
        }

        static string Argument(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Log || type == LogType.Warning) return;
            errors++;
            Line("HATA: " + message);
        }

        void Line(string text)
        {
            report.AppendLine(text);
            File.WriteAllText(Path.Combine(folder, "rapor.txt"), report.ToString());
        }

        static string N(double v, string format = "0.###") => v.ToString(format, CultureInfo.InvariantCulture);

        IEnumerator Run()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            game.Player.InputEnabled = false;
            bool trade = Array.IndexOf(Environment.GetCommandLineArgs(), "-benchTrade") >= 0;
            if (trade)
            {
                yield return Trade();
                Application.Quit();
                yield break;
            }
            game.Authority.IgnoreCargo = true;
            yield return new WaitForSeconds(3f);
            Line($"{SystemInfo.processorType} | {SystemInfo.graphicsDeviceName} | {Screen.width}x{Screen.height}");

            float.TryParse(Argument("-benchSize"), NumberStyles.Float, CultureInfo.InvariantCulture, out float only);
            foreach (float size in game.Config.voxelSizeOptions)
            {
                if (only > 0 && !Mathf.Approximately(only, size)) continue;
                var started = Time.realtimeSinceStartup;
                game.Rebuild(size);
                game.Authority.GrantAll(0);   // Rebuild satin alinanlari sifirlar
                var world = game.Terrain.World;
                Line($"\n## Voxel {N(size * 100, "0")} cm (kurulum {N(Time.realtimeSinceStartup - started, "0.00")} sn)");
                Line($"Tepe hacmi {N(world.InitialVolume, "0")} m3, voxel bellegi {world.VoxelBytes / 1048576} MB, ucgen {game.Terrain.Triangles / 1000} bin, " +
                     $"Unity toplam bellek {Profiler.GetTotalAllocatedMemoryLong() / 1048576} MB");
                yield return new WaitForSeconds(2f);
                yield return Measure("Bosta", 4f, null);
                yield return Shot($"v{N(size * 100, "0")}_baslangic");

                for (int tool = 0; tool < game.Config.tools.Length; tool++)
                {
                    Place(48f, -18f + tool * 6f, 38f);
                    game.User.Equip(tool);
                    yield return new WaitForSeconds(0.5f);
                    yield return Measure(game.Config.tools[tool].displayName, 12f, t => game.Player.SetLook(180f + math.sin(t * 1.3f) * 22f, 38f + math.sin(t * 0.7f) * 9f));
                    yield return Shot($"v{N(size * 100, "0")}_alet{tool + 1}");
                }

                // Aynı noktada derin çukur: üstteki kum içine kaymalı.
                Place(44f, 12f, 50f);
                game.User.Equip(2);
                yield return new WaitForSeconds(0.5f);
                yield return Measure("Kurek, ayni nokta", 15f, null);
                yield return Shot($"v{N(size * 100, "0")}_cukur");

                game.User.Equip(GameAuthority.DoomToolId);
                int spot = 0;
                Around(spot);
                yield return new WaitForSeconds(0.5f);
                // Her 3 saniyede tepenin baska bir yanina gecer ki isin bosa gitmesin.
                yield return Measure("Kiyamet Kuregi (test)", 18f, t =>
                {
                    if ((int)(t / 3f) != spot) Around(spot = (int)(t / 3f));
                });
                yield return Shot($"v{N(size * 100, "0")}_kiyamet");
                yield return Measure("Kiyamet sonrasi kum", 6f, null, false);
                // Ust uste vurus: taze tepenin 5 ayri yanina art arda Kiyamet, sonra kayma.
                game.Rebuild(size);
                game.Authority.IgnoreCargo = true;
                world = game.Terrain.World;
                yield return new WaitForSeconds(2f);
                Around(spot = 0);
                yield return new WaitForSeconds(0.5f);
                float next = 0;
                int hits = 0;
                yield return Measure("Ayri yerlere 5 Kiyamet", 7f, t =>
                {
                    if (hits >= 5 || t < next) return;
                    next = t + 1.2f;
                    Around(spot = hits++);
                    var eye = game.Player.Eye.transform;
                    game.Authority.Submit(new DigRequest { toolId = GameAuthority.DoomToolId, origin = eye.position, direction = eye.forward });
                }, false);
                yield return Shot($"v{N(size * 100, "0")}_ustuste");
                Line($"5 vurusta kalkan {N(world.RemovedVolume, "0")} m3");
                yield return Measure("5 vurus sonrasi kum", 10f, null, false);
                float settling = Time.time;
                while (world.AwakeChunks > 0 && Time.time - settling < 120f) yield return null;
                Line($"Kum, olcum bittikten sonra {N(Time.time - settling, "0.0")} sn daha akti (son kum siniri {world.SandLimit} chunk)");
                Line($"Korunum hatasi (0 olmali): {world.ConservationError()} birim | uyanik chunk {world.AwakeChunks} | " +
                     $"voxel bellegi {world.VoxelBytes / 1048576} MB | Unity toplam {Profiler.GetTotalAllocatedMemoryLong() / 1048576} MB");
            }
            Line($"\nKonsol hatasi: {errors}");
            Line("BITTI");
            Application.Quit();
        }

        /// <summary>Taşıma ve satış döngüsünü baştan sona dener (-benchTrade).</summary>
        IEnumerator Trade()
        {
            var authority = game.Authority;
            yield return new WaitForSeconds(1f);
            Line($"Baslangicta kap var: {authority.HasContainer}");
            authority.GiveTestMoney(30);
            authority.Submit(new BuyContainerRequest { containerId = 0 });
            yield return new WaitForSeconds(3f);
            var box = authority.Deliveries[0].position;
            game.Player.Teleport(box + new Vector3(0, 0.1f, 1.8f), 180f, 35f);
            yield return new WaitForSeconds(0.5f);
            authority.Submit(new UseRequest());
            yield return new WaitForSeconds(0.5f);
            yield return Shot("t1_kova");
            authority.Submit(new UseRequest());
            yield return new WaitForSeconds(0.5f);
            Line($"Kova alindi: {authority.HasBucket(0)}");
            authority.GrantAll(0);

            Place(44f, -10f, 40f);
            yield return new WaitForSeconds(0.5f);
            authority.Submit(new PutRequest { position = game.Player.transform.position + game.Player.transform.forward });
            yield return new WaitForSeconds(0.3f);
            Line($"Kova yere kondu: {authority.BucketOnGround}");
            game.User.Equip(2);
            yield return new WaitForSeconds(0.5f);
            game.User.AutoDig = true;
            yield return new WaitForSeconds(3f);
            game.User.AutoDig = false;
            var load = authority.Load(0, 2);
            var cargo = authority.Bucket;
            Line($"Kurekte {N(load.Total)} / {N(load.Capacity)} m3, dolu: {load.IsFull}, kovada {N(cargo.Total)}");
            yield return Shot("t2_kurek_dolu");
            for (int trip = 0; trip < 2; trip++)
            {
                authority.Submit(new UseRequest());
                yield return new WaitForSeconds(0.3f);
                Line($"Bosaltildi: kurekte {N(load.Total)}, kovada {N(cargo.Total)}");
                game.User.AutoDig = true;
                yield return new WaitForSeconds(3f);
                game.User.AutoDig = false;
            }
            Line($"Tepeden kalkan {N(game.Terrain.World.RemovedVolume)} m3");
            yield return Shot("t2_kova_dolu");
            load.Empty();
            game.Player.Teleport(authority.BucketPosition + new Vector3(0, 0.1f, 1f), 180f, 35f);
            yield return new WaitForSeconds(0.5f);
            authority.Submit(new UseRequest());
            yield return new WaitForSeconds(0.3f);
            Line($"Kova geri alindi: {authority.HasBucket(0)}");

            game.Player.Teleport(new Vector3(5f, 0.1f, 63.3f), 180f, 20f);
            yield return new WaitForSeconds(1f);
            yield return Shot("t3_satis");
            authority.Submit(new UseRequest());
            yield return new WaitForSeconds(0.3f);
            Line($"Satis sonrasi kasa {N(authority.Money)} TL, kovada {N(cargo.Total)}");
            yield return Shot("t4_satildi");
            // Katalog: kasik satin al, kutuyu ac, gelistir.
            yield return new WaitForSeconds(3f);
            authority.Reset();
            yield return new WaitForSeconds(0.3f);
            var hand = authority.Load(0, 0);
            hand.Add(0.03, 0);
            game.Player.Teleport(new Vector3(3f, 0.1f, 63f), 180f, 20f);
            yield return new WaitForSeconds(0.3f);
            authority.Submit(new UseRequest());
            authority.GiveTestMoney(game.Config.tools[1].price);
            authority.Submit(new BuyRequest { toolId = 1 });
            yield return new WaitForSeconds(3f);
            Line($"Kasik kutusu: {authority.Deliveries.Count}, kasik bizde: {authority.Owns(0, 1)}");
            game.Player.Teleport(authority.Deliveries[0].position + new Vector3(0, 0.1f, 1.8f), 180f, 30f);
            yield return new WaitForSeconds(0.5f);
            yield return Shot("t5_kutu");
            authority.Submit(new UseRequest());
            yield return new WaitForSeconds(0.3f);
            Line($"Kutu acildi, kasik bizde: {authority.Owns(0, 1)}");
            authority.GiveTestMoney(1000);
            authority.Submit(new BuyRequest { toolId = 2 });
            authority.Submit(new UpgradeRequest { toolId = 1, track = UpgradeTrack.Width });
            authority.Submit(new UpgradeRequest { toolId = 1, track = UpgradeTrack.Speed });
            authority.Submit(new UpgradeRequest { toolId = 1, track = UpgradeTrack.Power });
            yield return new WaitForSeconds(0.3f);
            game.User.Equip(1);
            Line($"Kurek siparisi: {authority.Ordered(0, 2)}, kasik seviyeleri {authority.Levels(0, 1).width}{authority.Levels(0, 1).speed}{authority.Levels(0, 1).power}, kasa {N(authority.Money)}");
            game.Catalog.Show(CatalogPage.Digging);
            yield return new WaitForSeconds(0.5f);
            yield return Shot("t6_katalog");
            authority.GiveTestMoney(1000);
            authority.Submit(new BuyContainerRequest { containerId = 0 });
            yield return new WaitForSeconds(3f);
            game.Player.Teleport(authority.Deliveries.Find(d => d.containerId == 0).position + new Vector3(0, 0.1f, 1.8f), 180f, 35f);
            yield return new WaitForSeconds(0.3f);
            authority.Submit(new UseRequest());
            yield return new WaitForSeconds(0.3f);
            authority.Submit(new BuyContainerRequest { containerId = 1 });
            yield return new WaitForSeconds(3f);
            var parcel = authority.Deliveries.Find(d => d.containerId == 1).position;
            game.Player.Teleport(parcel + new Vector3(0, 0.1f, 1.8f), 180f, 35f);
            game.Catalog.Show(CatalogPage.Carrying);
            yield return new WaitForSeconds(0.3f);
            yield return Shot("t7_tasima");
            authority.Submit(new UseRequest());
            yield return new WaitForSeconds(0.3f);
            game.Catalog.Show(CatalogPage.Closed);
            authority.Bucket.Add(1.5, 0);
            game.Player.Teleport(authority.BucketPosition + new Vector3(0, 0.1f, 1.8f), 180f, 35f);
            yield return new WaitForSeconds(0.5f);
            Line($"Kap: {authority.Bucket.Name} {N(authority.Bucket.Capacity)} m3");
            yield return Shot("t8_sepet");
            Line($"Korunum hatasi: {game.Terrain.World.ConservationError()} - konsol hatasi: {errors}");
        }

        void Place(float z, float x, float pitch)
        {
            float y = game.Terrain.World.hill.Height(x, z) + 0.3f;
            game.Player.Teleport(new Vector3(x, y, z), 180f, pitch);
        }

        void Around(int spot)
        {
            float angle = spot * 60f;
            var position = Quaternion.Euler(0, angle, 0) * new Vector3(0, 0, 46f);
            position.y = game.Terrain.World.hill.Height(position.x, position.z) + 0.3f;
            game.Player.Teleport(position, angle + 180f, 18f);
        }

        IEnumerator Measure(string label, float seconds, Action<float> aim, bool dig = true)
        {
            var frames = new List<float>(20000);
            var world = game.Terrain.World;
            bool digging = dig && label != "Bosta";
            double before = world.RemovedVolume;
            // Onceki ekran goruntusunun kaydi ilk karelere yansimasin.
            yield return null;
            yield return null;
            game.User.AutoDig = digging;
            float start = Time.time;
            yield return null;
            while (Time.time - start < seconds)
            {
                aim?.Invoke(Time.time - start);
                frames.Add(Time.unscaledDeltaTime * 1000f);
                yield return null;
            }
            float elapsed = Time.time - start;
            game.User.AutoDig = false;
            yield return null;

            frames.Sort();
            float total = 0;
            foreach (float f in frames) total += f;
            float worst = frames[frames.Count - 1];
            float p99 = frames[(int)(frames.Count * 0.99f)];
            string rate = "";
            if (digging)
            {
                var tool = game.Authority.Tool(game.User.ToolId);
                rate = $" | hiz {N((world.RemovedVolume - before) / elapsed)} m3/sn (hedef {N(tool.Rate(game.Authority.Levels(0, game.User.ToolId)))})";
            }
            int slow = frames.FindAll(f => f > 16.7f).Count;
            Line($"{label}: ort {N(1000f * frames.Count / total, "0")} FPS | %99 {N(p99, "0.0")} ms | en kotu {N(worst, "0.0")} ms | 16,7 ms ustu {slow}/{frames.Count}{rate}");
        }

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            var texture = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), texture.EncodeToPNG());
            Destroy(texture);
        }
    }
}
