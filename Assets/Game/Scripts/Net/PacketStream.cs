using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;

namespace BDY
{
    /// <summary>
    /// Bir misafire giden sıralı paketler. Paketler arka planda sıkıştırılır, parça parça gönderilir;
    /// yolda en çok Window kadar onaylanmamış veri durur, böylece büyük veri hattı tıkamaz.
    /// </summary>
    public class PacketSender
    {
        public const int Piece = 8 * 1024;
        const long Window = 128 * 1024;

        readonly Queue<Task<byte[]>> queue = new Queue<Task<byte[]>>();
        byte[] head;
        int at;
        long acked;

        public long Sent { get; private set; }
        public int Waiting => queue.Count;
        public bool Empty => head == null && queue.Count == 0;
        /// <summary>Kuyruktaki ve yoldaki veri; sıkışması süren paketler sayılmaz.</summary>
        public long Backlog => Sent - acked + (head != null ? head.Length - at : 0);

        public void Add(Task<byte[]> packet) => queue.Enqueue(packet);

        /// <summary>Gönderilmeye başlanmamış paketler artık geçersiz.</summary>
        public void Drop() => queue.Clear();

        public void Acknowledge(long received) => acked = Math.Max(acked, Math.Min(received, Sent));

        /// <summary>Şimdi gönderilebilecek parçayı verir.</summary>
        public bool Next(out ArraySegment<byte> piece)
        {
            piece = default;
            if (head == null)
            {
                if (queue.Count == 0 || !queue.Peek().IsCompleted) return false;
                head = queue.Dequeue().Result;
                at = 0;
            }
            if (Sent - acked >= Window) return false;
            int count = Math.Min(Piece, head.Length - at);
            piece = new ArraySegment<byte>(head, at, count);
            at += count;
            Sent += count;
            if (at == head.Length) head = null;
            return true;
        }

        /// <summary>Uzunluk ve sıkışık içerik.</summary>
        public static Task<byte[]> Pack(Action<BinaryWriter> write) => Task.Run(() =>
        {
            var data = new MemoryStream();
            data.Write(new byte[4], 0, 4);
            using (var zip = new DeflateStream(data, CompressionLevel.Fastest, true))
            using (var writer = new BinaryWriter(new BufferedStream(zip, 1 << 16)))
                write(writer);
            data.Position = 0;
            data.Write(BitConverter.GetBytes((int)data.Length - 4), 0, 4);
            return data.ToArray();
        });
    }

    /// <summary>Parçaları birleştirir, arka planda açar ve geldikleri sırayla verir.</summary>
    public class PacketReceiver
    {
        const int Largest = 256 * 1024 * 1024;

        readonly Queue<Task<byte[]>> ready = new Queue<Task<byte[]>>();
        readonly byte[] size = new byte[4];
        byte[] packet;
        int at;

        public long Received { get; private set; }
        /// <summary>Gelmekte olan paketin ne kadarı ulaştı (0-1).</summary>
        public float Progress => packet == null || packet.Length == 0 ? 0f : at / (float)packet.Length;

        public void Add(byte[] piece, int count)
        {
            Received += count;
            for (int i = 0; i < count;)
            {
                if (packet == null)
                {
                    size[at++] = piece[i++];
                    if (at < 4) continue;
                    int length = BitConverter.ToInt32(size, 0);
                    if (length <= 0 || length > Largest) throw new InvalidDataException("Paket boyu bozuk");
                    packet = new byte[length];
                    at = 0;
                    continue;
                }
                int part = Math.Min(count - i, packet.Length - at);
                Buffer.BlockCopy(piece, i, packet, at, part);
                at += part;
                i += part;
                if (at < packet.Length) continue;
                var whole = packet;
                ready.Enqueue(Task.Run(() => Open(whole)));
                packet = null;
                at = 0;
            }
        }

        static byte[] Open(byte[] packed)
        {
            using var zip = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress);
            var data = new MemoryStream();
            zip.CopyTo(data);
            return data.ToArray();
        }

        public bool Next(out byte[] data)
        {
            data = null;
            if (ready.Count == 0 || !ready.Peek().IsCompleted) return false;
            data = ready.Dequeue().Result;
            return true;
        }
    }
}
