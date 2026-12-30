using System.Globalization;
using UnityEngine;

namespace BDY
{
    /// <summary>Taşıma ile ilgili ekran yazıları.</summary>
    public static class CarryText
    {
        static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

        static string Amount(Cargo cargo) =>
            $"{cargo.Total.ToString("0.00", Turkish)} / {cargo.Capacity.ToString("0.##", Turkish)} m³";

        /// <summary>Eldeki kap; el boşsa en yakın dolu kap.</summary>
        public static string Status(GameAuthority authority, Vector3 from)
        {
            var held = authority.Held(0);
            if (held != null) return $"Elinde: {held.Definition.displayName} {Amount(held.Cargo)}";

            Carrier best = null;
            float distance = float.MaxValue;
            foreach (var carrier in authority.Carriers)
            {
                float d = Vector3.Distance(from, carrier.Position);
                if (!carrier.OnGround || carrier.Cargo.Total <= 0 || d >= distance) continue;
                best = carrier;
                distance = d;
            }
            return best == null ? null : $"{best.Definition.displayName}: {Amount(best.Cargo)} · {distance:0} m";
        }

        /// <summary>E tuşunun ne yapacağı; bir şey yapmayacaksa null.</summary>
        public static string Hint(GameAuthority authority)
        {
            var target = authority.PeekUse(0);
            switch (target.kind)
            {
                case UseKind.Sell:
                    double value = authority.SaleValue(0);
                    return "E: sat (" + value.ToString(value < 100 ? "0.#" : "#,0", Turkish) + " ₺)";
                case UseKind.Pour: return $"E: {target.carrier.Definition.displayName} içine boşalt";
                case UseKind.Transfer: return $"E: elindekini {target.carrier.Definition.displayName} içine aktar";
                case UseKind.PickUp: return $"E: {target.carrier.Definition.displayName} al";
                default: return null;
            }
        }
    }
}
