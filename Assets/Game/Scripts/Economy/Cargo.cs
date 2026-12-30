using System;

namespace BDY
{
    /// <summary>Bir aletin ya da kovanın içindeki yük. Sahneden bağımsızdır.</summary>
    public class Cargo
    {
        public string Name;
        /// <summary>m³</summary>
        public double Capacity;
        public double Sand { get; private set; }
        public double Rock { get; private set; }

        public double Total => Sand + Rock;
        public double Free => Math.Max(0, Capacity - Total);
        /// <summary>Kapasitenin %2'sinden az yer kaldıysa dolu sayılır; kırıntı için kazılmaz.</summary>
        public bool IsFull => Free <= Capacity * 0.02;

        public void Add(double volume, double rockShare)
        {
            Rock += volume * rockShare;
            Sand += volume * (1 - rockShare);
        }

        public double Value(MaterialDefinition sand, MaterialDefinition rock) =>
            Sand * sand.pricePerCubicMeter + Rock * rock.pricePerCubicMeter;

        /// <summary>Sığdığı kadarını diğer kaba boşaltır.</summary>
        public void MoveTo(Cargo other)
        {
            if (Total <= 0) return;
            double share = Math.Min(1, other.Free / Total);
            other.Sand += Sand * share;
            other.Rock += Rock * share;
            Sand -= Sand * share;
            Rock -= Rock * share;
        }

        public void Empty() => Sand = Rock = 0;

        /// <summary>Kayıttan geri yükleme.</summary>
        public void Restore(double sand, double rock)
        {
            Sand = sand;
            Rock = rock;
        }
    }
}
