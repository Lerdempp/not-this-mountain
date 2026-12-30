using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BDY
{
    /// <summary>Sahnedeki tek başlangıç noktası: araziyi, yetkiliyi ve oyuncuyu kurar.</summary>
    public partial class Game : MonoBehaviour
    {
        [SerializeField] GameConfig config;

        public GameConfig Config => config;
        public VoxelTerrain Terrain { get; private set; }
        public GameAuthority Authority { get; private set; }
        public PlayerController Player { get; private set; }
        public ToolUser User { get; private set; }
        public Catalog Catalog { get; private set; }
        public Settings Settings { get; private set; }
        public NetSession Net { get; private set; }
        public CoopMenu Coop { get; private set; }
        public float VoxelSize { get; private set; }

        InputAction reset, voxel, escape, click, money, mastery;

        public void SetConfig(GameConfig value) => config = value;

        void Awake()
        {
            Application.runInBackground = true;
            VoxelSize = config.voxelSize;

            Terrain = new GameObject("Arazi").AddComponent<VoxelTerrain>();
            Terrain.Build(config, VoxelSize);
            Authority = new GameAuthority(Terrain, config);

            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Zemin";
            ground.transform.position = new Vector3(0, -0.52f, 0);
            ground.transform.localScale = new Vector3(600, 1, 600);
            ground.GetComponent<MeshRenderer>().sharedMaterial = config.groundMaterial;

            var body = new GameObject("Oyuncu");
            body.AddComponent<CharacterController>();
            Player = body.AddComponent<PlayerController>();
            Player.Terrain = Terrain;
            User = body.AddComponent<ToolUser>();
            User.Init(Player, Authority, config);
            Spawn();

            Authority.PlayerPosition = _ => Player.transform.position;
            Authority.SellPosition = SellPoint.Position;
            Authority.PlayerYaw = _ => Player.Yaw;
            Authority.PlayerGrounded = _ => Player.Grounded;
            Authority.Buried += _ => Spawn();
            new GameObject("Satış noktası").AddComponent<SellPoint>().Init(config);
            var carry = body.AddComponent<CarryView>();
            carry.Init(Player, User, Authority, config);
            gameObject.AddComponent<BucketView>().Init(Authority, config, carry.Sand);
            gameObject.AddComponent<DeliveryView>().Init(Authority, config);
            gameObject.AddComponent<CarryExtrasView>().Init(Player, Authority, carry.Sand);
            Catalog = gameObject.AddComponent<Catalog>();
            Catalog.Init(this);
            Settings = gameObject.AddComponent<Settings>();
            Settings.Init(this);
            Net = gameObject.AddComponent<NetSession>();
            gameObject.AddComponent<CoopView>().Init(this);
            Coop = gameObject.AddComponent<CoopMenu>();
            Coop.Init(this);

            gameObject.AddComponent<DigFeedback>().Init(Player, Authority, Terrain, config);
            gameObject.AddComponent<Hud>().Init(this);

            reset = Key("<Keyboard>/r");
            voxel = Key("<Keyboard>/v");
            escape = Key("<Keyboard>/escape");
            click = Key("<Mouse>/leftButton");
            money = Key("<Keyboard>/f2");
            mastery = Key("<Keyboard>/f3");

            StartSaving();

            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-benchmark") >= 0)
                gameObject.AddComponent<Benchmark>().Init(this);
        }

        static InputAction Key(string binding)
        {
            var action = new InputAction(binding: binding);
            action.Enable();
            return action;
        }

        /// <summary>Tepenin güney yamacında, yukarı bakarak başlar.</summary>
        public void Spawn()
        {
            float z = 48f;
            Player.Teleport(new Vector3(0, Terrain.World.hill.Height(0, z) + 0.3f, z), 180f, 15f);
        }

        /// <summary>Testler için: arabayı katalogdan almadan park yerine koyar.</summary>
        public void GiveBarrow() => Authority.AddBarrow(config.wheelbarrow, SellPoint.BarrowPosition, 180f);

        public void Rebuild(float voxelSize)
        {
            VoxelSize = voxelSize;
            Terrain.Build(config, voxelSize);
            Authority.Reset();
            Spawn();
        }

        void Update()
        {
            AutoSave();
            if (!Player.InputEnabled) return;
            if (click.WasPressedThisFrame() && !Catalog.Open && !Settings.Hovered && !Coop.Hovered) Cursor.lockState = CursorLockMode.Locked;
            if (escape.WasPressedThisFrame()) Cursor.lockState = CursorLockMode.None;
            Cursor.visible = Cursor.lockState != CursorLockMode.Locked;
            if (Coop.Typing) return;
            if (money.WasPressedThisFrame()) Authority.GiveTestMoney(500);
            if (mastery.WasPressedThisFrame()) Authority.GiveTestMastery(0);
            if (reset.WasPressedThisFrame())
            {
                SaveBeforeReset();
                Rebuild(VoxelSize);
            }
            if (voxel.WasPressedThisFrame())
            {
                SaveBeforeReset();
                var options = config.voxelSizeOptions;
                int i = Array.FindIndex(options, o => Mathf.Approximately(o, VoxelSize));
                Rebuild(options[(i + 1) % options.Length]);
            }
        }
    }
}
