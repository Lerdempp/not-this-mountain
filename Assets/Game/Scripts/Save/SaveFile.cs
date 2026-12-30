using System;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using UnityEngine;

namespace BDY
{
    /// <summary>
    /// Sıkıştırılmış kayıt dosyası. Önce geçici dosyaya yazılır, eski kayıt .yedek olur; yazma yarıda
    /// kalsa da eldeki kayıt bozulmaz. Sıkıştırma ve disk arka planda yapılır, oyun takılmaz.
    /// </summary>
    public static class SaveFile
    {
        static Task writing = Task.CompletedTask;

        public static string DefaultPath => Path.Combine(Application.persistentDataPath, "kayit.bdy");
        public static string Backup(string path) => path + ".yedek";

        public static void Write(string path, byte[] data, int length, bool wait)
        {
            writing.Wait();
            writing = Task.Run(() =>
            {
                var temp = path + ".yeni";
                using (var file = File.Create(temp))
                using (var zip = new GZipStream(file, System.IO.Compression.CompressionLevel.Fastest))
                    zip.Write(data, 0, length);
                if (File.Exists(path)) File.Replace(temp, path, Backup(path));
                else File.Move(temp, path);
            });
            if (wait) writing.Wait();
        }

        public static void Flush() => writing.Wait();

        /// <summary>Dosya yoksa ya da açılamıyorsa null.</summary>
        public static byte[] Read(string path)
        {
            Flush();
            if (!File.Exists(path)) return null;
            try
            {
                using var file = File.OpenRead(path);
                using var zip = new GZipStream(file, CompressionMode.Decompress);
                var data = new MemoryStream();
                zip.CopyTo(data);
                return data.ToArray();
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException)
            {
                Debug.LogWarning($"Kayıt okunamadı: {path} ({e.Message})");
                return null;
            }
        }
    }
}
