using System;
using System.IO;
using UnityEngine;

namespace BDY
{
    /// <summary>Oyunu kaydeder ve yükler: dakikada bir, çıkışta ve sıfırlamadan önce.</summary>
    public partial class Game
    {
        /// <summary>Testler ve ölçüm koşusu oyuncunun kaydına dokunmaz.</summary>
        public static bool SaveEnabled = true;
        // 2: kaşık hediyesi kalktı, satış toplamı artık yazılmıyor. 3: tepe sırtlı oldu. 4: kopmuş kayalar.
        const int SaveMagic = 0x42445931, SaveVersion = 4;
        const float AutoSaveSeconds = 60f;

        float nextSave;
        bool persist;
        bool Persists => persist && !Net.SharesDisk;

        void StartSaving()
        {
            persist = SaveEnabled && Array.IndexOf(Environment.GetCommandLineArgs(), "-benchmark") < 0;
            if (!persist) return;
            var path = SaveFile.DefaultPath;
            if (!Load(path) && !Load(SaveFile.Backup(path)) && File.Exists(path))
            {
                // Açılamayan kaydın üstüne yazılmasın.
                File.Copy(path, path + ".bozuk", true);
            }
            nextSave = Time.time + AutoSaveSeconds;
        }

        void AutoSave()
        {
            if (!Persists || Time.time < nextSave) return;
            nextSave = Time.time + AutoSaveSeconds;
            Save(SaveFile.DefaultPath, false);
        }

        /// <summary>R ve V her şeyi sıfırlar; yanlışlıkla basılırsa diye önceki hâl ayrı dosyada kalır.</summary>
        void SaveBeforeReset()
        {
            if (Persists) Save(SaveFile.DefaultPath + ".sifirlama-oncesi", true);
        }

        void OnApplicationQuit()
        {
            if (Persists) Save(SaveFile.DefaultPath, true);
        }

        public void Save(string path, bool wait)
        {
            var head = new MemoryStream();
            using (var writer = new BinaryWriter(head, System.Text.Encoding.UTF8, true))
            {
                writer.Write(SaveMagic);
                writer.Write(SaveVersion);
                writer.Write(VoxelSize);
            }
            var world = Terrain.World.Snapshot();
            var tail = new MemoryStream();
            using (var writer = new BinaryWriter(tail, System.Text.Encoding.UTF8, true))
            {
                Authority.Write(writer);
                var position = Player.transform.position;
                writer.Write(position.x);
                writer.Write(position.y);
                writer.Write(position.z);
                writer.Write(Player.Yaw);
                writer.Write(User.ToolId);
            }
            // Arazi arka planda açılıp yazılır; oyun yalnız yukarıdaki kısa anda bekler.
            SaveFile.Write(path, file =>
            {
                head.WriteTo(file);
                using (var writer = new BinaryWriter(file, System.Text.Encoding.UTF8, true)) world.Write(writer);
                tail.WriteTo(file);
            }, wait);
        }

        public bool Load(string path)
        {
            var data = SaveFile.Read(path);
            if (data == null) return false;
            try
            {
                using var reader = new BinaryReader(new MemoryStream(data));
                if (reader.ReadInt32() != SaveMagic) return false;
                int version = reader.ReadInt32();
                if (version < 1 || version > SaveVersion) return false;
                Rebuild(reader.ReadSingle());
                Terrain.World.Read(reader);
                Terrain.MeshEverything();
                Authority.Read(reader, version);
                var position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                Player.Teleport(position, reader.ReadSingle(), 15f);
                int tool = reader.ReadInt32();
                User.Equip(Authority.Owns(0, tool) ? tool : 0);
                if (version < 3)
                {
                    // Eski kazı yeni şekle uymaz: para ve aletler kalır, tepe baştan kurulur.
                    File.Copy(path, path + ".eski-tepe", true);
                    Terrain.Build(config, VoxelSize);
                    Spawn();
                }
                return true;
            }
            catch (IOException e)
            {
                Debug.LogWarning($"Kayıt yarım: {path} ({e.Message})");
                Rebuild(VoxelSize);
                return false;
            }
        }
    }
}
