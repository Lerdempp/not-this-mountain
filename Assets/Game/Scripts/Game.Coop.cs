using System.IO;

namespace BDY
{
    /// <summary>Odaya girince ev sahibinin tepesi kurulur, çıkınca oyuncu kendi tepesine döner.</summary>
    public partial class Game
    {
        public WorldSync Sync { get; private set; }
        /// <summary>Başkasının tepesindeyiz: kaydedilmez, baştan kurulmaz.</summary>
        public bool Visiting => own != null;
        SaveData own;

        void StartCoop()
        {
            Net = gameObject.AddComponent<NetSession>();
            Sync = gameObject.AddComponent<WorldSync>();
            Sync.Init(Net, Terrain, Authority, Enter, Return);
            gameObject.AddComponent<CoopView>().Init(this);
            Coop = gameObject.AddComponent<CoopMenu>();
            Coop.Init(this);
        }

        void Enter(float voxelSize)
        {
            if (own == null)
            {
                if (Persists) Save(SaveFile.DefaultPath, true);
                own = Capture();
            }
            Rebuild(voxelSize);
        }

        void Return()
        {
            if (own == null) return;
            var data = new MemoryStream();
            own.WriteTo(data);
            own = null;
            if (!Load(data.ToArray())) Rebuild(config.voxelSize);
        }
    }
}
