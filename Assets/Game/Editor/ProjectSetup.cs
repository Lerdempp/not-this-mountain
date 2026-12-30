using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BDY.EditorTools
{
    /// <summary>Veri varlıklarını ve sahneyi kurar, Windows derlemesi alır. Var olan değerleri ezmez.</summary>
    public static class ProjectSetup
    {
        const string Data = "Assets/Game/Data";
        const string ScenePath = "Assets/Game/Kazma.unity";

        [MenuItem("BDY/Projeyi kur")]
        public static void Run()
        {
            var config = CreateData();
            BuildScene(config);
            PlayerSettings.productName = "Bu Dagda Yok";
            PlayerSettings.companyName = "BuDagdaYok";
            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            AssetDatabase.SaveAssets();
            Debug.Log("BDY: proje kuruldu.");
        }

        /// <summary>Yalnızca veri varlıklarını kurar; sahneye dokunmaz.</summary>
        [MenuItem("BDY/Verileri güncelle")]
        public static void UpdateData()
        {
            CreateData();
            AssetDatabase.SaveAssets();
        }

        static GameConfig CreateData()
        {
            Directory.CreateDirectory(Data);
            AssetDatabase.Refresh();

            var sand = Asset<MaterialDefinition>("Kum", m =>
            {
                m.displayName = "Kum";
                m.color = new Color(0.80f, 0.63f, 0.37f);
                m.reposeAngle = 34f;
            });
            var rock = Asset<MaterialDefinition>("Kaya", m =>
            {
                m.displayName = "Kaya";
                m.color = new Color(0.40f, 0.37f, 0.36f);
                m.reposeAngle = 90f;
                m.pricePerCubicMeter = 300f;
            });

            var hand = Tool("1 El", "El", ToolVisual.Hand, 0.01f, 0.03f, 0.55f, 0.4f, new Vector3(1.4f, 0.7f, 0.8f), 2f, 2.5f, 0.12f, 0.75f, 0.03f, 0f, 5f);
            var spoon = Tool("2 Kasik", "Kaşık", ToolVisual.Spoon, 0.05f, 0.2f, 0.4f, 0.28f, new Vector3(0.8f, 0.8f, 1.35f), 2f, 2.6f, 0.08f, 1.6f, 0.06f, 40f, 20f);
            var shovel = Tool("3 Kurek", "Kürek", ToolVisual.Shovel, 0.4f, 2.5f, 0.8f, 0.5f, new Vector3(1.45f, 0.65f, 1.1f), 4f, 3.2f, 0.45f, 0.95f, 0.3f, 500f, 100f);
            var steel = Tool("4 Celik Kurek", "Çelik Kürek", ToolVisual.SteelShovel, 4f, 18f, 0.8f, 0.6f, new Vector3(1.4f, 0.7f, 1.1f), 4f, 3.4f, 0.55f, 0.85f, 3f, 8000f, 160f);
            var giant = Tool("5 Dev Kurek", "Dev Kürek", ToolVisual.GiantShovel, 25f, 100f, 1f, 0.8f, new Vector3(1.5f, 0.8f, 1.1f), 4f, 5f, 0.8f, 0.7f, 25f, 80000f, 1600f);
            var rocket = Tool("6 Roketli Kurek", "Roketli Kürek", ToolVisual.RocketShovel, 120f, 300f, 0.9f, 0.8f, new Vector3(1f, 1f, 1.6f), 2f, 6f, 1f, 0.6f, 110f, 500000f, 10000f);
            var apocalypse = Tool("7 Kiyamet Kuregi", "Kıyamet Küreği", ToolVisual.DoomShovel, 320f, 500f, 1.2f, 1f, Vector3.one, 2f, 10f, 1.2f, 0.45f, 390f, 3000000f, 60000f);
            Mastery(hand, "İki elle kazma", 0.5f, 1f);
            Mastery(spoon, "Çift kaşık", 0.5f, 1f);
            Mastery(shovel, "Durmadan kazma", 0.6f, 1f);
            Mastery(steel, "Zıplayıp saplama (havada vur)", 1f, 3f);
            Mastery(giant, "Savurma (geniş darbe, taşları uçurur)", 1f, 1.5f);
            Mastery(rocket, "Atılıp tünel açma", 0.5f, 1f);
            Mastery(apocalypse, "Şarjlı dev darbe (basılı tut, bırak)", 1f, 3f);
            var doom = Tool("Test Kiyamet Kuregi", "Kıyamet Küreği (test)", ToolVisual.DoomShovel, 320f, 500f, 1.2f, 1f, Vector3.one, 2f, 25f, 1.2f, 0.45f, 0.1f, 0f, 10f);

            var bucket = Container("Kap 2 Kova", "Kova", ContainerVisual.Bucket, 0.6f, 30f);
            var basket = Container("Kap 3 Sepet", "Sepet", ContainerVisual.Basket, 2f, 400f);
            var wheelbarrow = Asset<ContainerDefinition>("Kap 4 El Arabasi", c =>
            {
                c.displayName = "El arabası";
                c.visual = ContainerVisual.Wheelbarrow;
                c.price = 2000f;
                c.capacity = 5f;
                c.price = 0f;
                c.moveFactor = 0.8f;
            });

            var terrain = MaterialAsset("Arazi", "BDY/VoxelTerrain", m =>
            {
                m.SetColor("_SandColor", sand.color);
                m.SetColor("_RockColor", rock.color);
            });
            var dust = MaterialAsset("Toz", "BDY/Dust", null);
            var debris = Lit("Kirinti", Color.white, 0f, "Universal Render Pipeline/Particles/Lit");
            var ground = Lit("Zemin", new Color(0.36f, 0.42f, 0.22f), 0f);
            var skin = Lit("Ten", new Color(0.85f, 0.6f, 0.45f), 0.2f);
            var metal = Lit("Metal", new Color(0.75f, 0.77f, 0.8f), 0.7f);
            metal.SetFloat("_Metallic", 0.8f);
            var wood = Lit("Tahta", new Color(0.45f, 0.29f, 0.15f), 0.15f);

            var config = Asset<GameConfig>("Oyun", c =>
            {
                c.voxelSize = 0.15f;
                c.voxelSizeOptions = new[] { 0.10f, 0.15f, 0.25f };
                c.hillHeight = 30f;
            });
            config.sand = sand;
            config.rock = rock;
            config.tools = new[] { hand, spoon, shovel, steel, giant, rocket, apocalypse };
            config.containers = new[] { bucket, basket };
            config.wheelbarrow = wheelbarrow;
            config.doomShovelTest = doom;
            config.terrainMaterial = terrain;
            config.groundMaterial = ground;
            config.dustMaterial = dust;
            config.debrisMaterial = debris;
            config.skinMaterial = skin;
            config.metalMaterial = metal;
            config.woodMaterial = wood;
            EditorUtility.SetDirty(config);

            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset pipeline)
            {
                pipeline.shadowDistance = 90f;
                EditorUtility.SetDirty(pipeline);
            }

            return config;
        }

        static void BuildScene(GameConfig config)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Güneş").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.95f, 0.85f);
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, 205f, 0);

            RenderSettings.skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.66f, 0.85f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.45f, 0.45f);
            RenderSettings.ambientGroundColor = new Color(0.25f, 0.21f, 0.17f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 120f;
            RenderSettings.fogEndDistance = 500f;
            RenderSettings.fogColor = new Color(0.68f, 0.75f, 0.83f);

            new GameObject("Oyun").AddComponent<Game>().SetConfig(config);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        static T Asset<T>(string name, System.Action<T> create) where T : ScriptableObject
        {
            string path = $"{Data}/{name}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            create(asset);
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        static ToolDefinition Tool(string file, string display, ToolVisual visual, float baseRate, float maxRate,
            float baseInterval, float maxInterval, Vector3 axes, float exponent, float range, float shake, float pitch, float carry, float price, float upgrade) =>
            Asset<ToolDefinition>(file, t =>
            {
                t.displayName = display;
                t.visual = visual;
                t.baseRate = baseRate;
                t.maxRate = maxRate;
                t.baseInterval = baseInterval;
                t.maxInterval = maxInterval;
                t.shapeAxes = axes;
                t.shapeExponent = exponent;
                t.range = range;
                t.carryCapacity = carry;
                t.price = price;
                t.upgradePrice = upgrade;
                t.shake = shake;
                t.soundPitch = pitch;
            });

        /// <summary>Yalnızca boşsa doldurur; elle verilen ayarın üstüne yazmaz.</summary>
        static void Mastery(ToolDefinition tool, string name, float interval, float volume)
        {
            if (!string.IsNullOrEmpty(tool.masteryName)) return;
            tool.masteryName = name;
            tool.masteryInterval = interval;
            tool.masteryVolume = volume;
            EditorUtility.SetDirty(tool);
        }

        static ContainerDefinition Container(string file, string display, ContainerVisual visual, float capacity, float price) =>
            Asset<ContainerDefinition>(file, c =>
            {
                c.displayName = display;
                c.visual = visual;
                c.capacity = capacity;
                c.price = price;
            });

        static Material MaterialAsset(string name, string shaderName, System.Action<Material> create)
        {
            string path = $"{Data}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find(shaderName));
            create?.Invoke(material);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static Material Lit(string name, Color color, float smoothness, string shader = "Universal Render Pipeline/Lit") =>
            MaterialAsset(name, shader, m =>
            {
                m.SetColor("_BaseColor", color);
                m.SetFloat("_Smoothness", smoothness);
            });

        [MenuItem("BDY/Windows derlemesi al")]
        public static void Build()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-buildOut");
            string output = i >= 0 ? args[i + 1] : "Builds/Windows/BuDagdaYok.exe";
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = output,
                target = BuildTarget.StandaloneWindows64,
            });
            Debug.Log($"BDY derleme: {report.summary.result}, hata {report.summary.totalErrors}");
            if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
