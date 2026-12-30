using System.Globalization;
using UnityEngine;

namespace BDY
{
    /// <summary>El arabası ve büyük taşlarla ilgili ekran yazıları.</summary>
    public static class CarryText
    {
        static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

        public static string Status(GameAuthority authority, Vector3 from)
        {
            var stone = authority.HeldStone(0);
            if (stone != null) return $"Elinde: taş {stone.Volume.ToString("0.00", Turkish)} m³";
            var barrow = authority.Barrow;
            if (barrow == null) return null;
            string amount = $"{barrow.Cargo.Total.ToString("0.00", Turkish)} / {barrow.Cargo.Capacity.ToString("0.##", Turkish)} m³";
            if (authority.Pushing(0))
            {
                float lean = Mathf.Abs(barrow.Roll);
                return $"El arabası: {amount}" + (lean > 12f ? (barrow.Roll > 0 ? "  ◄ yatıyor" : "  yatıyor ►") : "");
            }
            return $"El arabası: {amount} · {Vector3.Distance(from, barrow.transform.position):0} m";
        }

        /// <summary>E tuşunun arabayla yapacağı iş; yoksa null (kova ve satış ipuçları geçerli).</summary>
        public static string Hint(GameAuthority authority)
        {
            switch (authority.PeekCarry(0))
            {
                case CarryUse.Sell:
                    double value = authority.SaleValue(0);
                    return "E: sat (" + value.ToString(value < 100 ? "0.#" : "#,0", Turkish) + " ₺)";
                case CarryUse.Stand: return "E: arabayı kaldır";
                case CarryUse.Scoop: return "E: yığını topla";
                case CarryUse.Pour: return "E: arabaya boşalt";
                case CarryUse.Transfer: return "E: kabı arabaya aktar";
                case CarryUse.Grab: return "E: arabayı tut";
                case CarryUse.TakeStone: return "E: taşı al";
                case CarryUse.StowStone: return "E: taşı içine koy";
                default: return authority.HeldStone(0) != null ? "Q: taşı bırak" : authority.Pushing(0) ? "Q: arabayı bırak" : null;
            }
        }
    }
}
