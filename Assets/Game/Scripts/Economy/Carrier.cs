using UnityEngine;

namespace BDY
{
    /// <summary>Dünyadaki bir kap: yerde durur ya da bir oyuncunun elindedir.</summary>
    public class Carrier
    {
        public const int Nobody = -1;

        public ContainerDefinition Definition;
        public Cargo Cargo;
        /// <summary>Yerdeyken durduğu nokta ve baktığı yön.</summary>
        public Vector3 Position;
        public float Yaw;
        public int Holder = Nobody;
        /// <summary>Sıfırlayınca döndüğü yer.</summary>
        public Vector3 Start;
        public float StartYaw;

        public bool OnGround => Holder == Nobody;
    }
}
