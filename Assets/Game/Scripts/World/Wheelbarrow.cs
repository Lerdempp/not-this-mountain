using System;
using Unity.Mathematics;
using UnityEngine;

namespace BDY
{
    /// <summary>
    /// El arabası. Bırakılınca gerçek fizik objesidir; itilirken duruşu araziden hesaplanır ve
    /// yana yatışı (enine eğim, keskin dönüş, yük) bir yaya bağlıdır. Fazla yatarsa devrilir.
    /// </summary>
    public class Wheelbarrow : MonoBehaviour
    {
        /// <summary>Oyuncudan arabanın ortasına uzaklık.</summary>
        public const float Reach = 1.35f;
        const float WheelZ = 0.6f;

        public ContainerDefinition Definition { get; private set; }
        public Cargo Cargo { get; private set; }
        public Rigidbody Body { get; private set; }
        public int Holder { get; private set; } = -1;
        public bool Pushed => Holder >= 0;
        /// <summary>Yan yatmış; tutulmadan önce kaldırılması gerekir.</summary>
        public bool Tipped => !Pushed && Vector3.Angle(transform.up, Vector3.up) > 45f;
        /// <summary>İterkenki yana yatış (derece).</summary>
        public float Roll => roll;

        /// <summary>Yük taşıyan araba devrildi.</summary>
        public event Action Spilled;

        VoxelTerrain terrain;
        Func<int, Vector3> playerPosition;
        Func<int, float> playerYaw;
        Collider[] colliders;
        readonly Collider[] hits = new Collider[8];
        Transform load;
        Vector3 start, velocity, lastFeet;
        float startYaw, roll, rollVelocity, lastYaw, wake;

        public static Wheelbarrow Create(ContainerDefinition definition, GameConfig config, VoxelTerrain terrain,
            Func<int, Vector3> playerPosition, Func<int, float> playerYaw, Vector3 position, float yaw)
        {
            var barrow = new GameObject(definition.displayName).AddComponent<Wheelbarrow>();
            barrow.Definition = definition;
            barrow.Cargo = new Cargo { Name = definition.displayName, Capacity = definition.capacity };
            barrow.terrain = terrain;
            barrow.playerPosition = playerPosition;
            barrow.playerYaw = playerYaw;
            barrow.start = position;
            barrow.startYaw = yaw;
            barrow.Build(config);
            barrow.ResetToStart();
            return barrow;
        }

        public void ResetToStart()
        {
            Cargo.Empty();
            Holder = -1;
            Stand(start, startYaw);
        }

        /// <summary>Arabayı verilen yerde dik ve durur hâlde koyar.</summary>
        public void Stand(Vector3 position, float yaw)
        {
            position.y = Ground(position, position.y) + 0.02f;
            var rotation = Quaternion.Euler(0, yaw, 0);
            roll = rollVelocity = 0;
            SetPushed(false);
            Body.position = position;
            Body.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            Body.linearVelocity = Body.angularVelocity = Vector3.zero;
        }

        /// <summary>Yattığı yerde ayağa kaldırır.</summary>
        public void Right() => Stand(transform.position + Vector3.up * 0.3f, transform.eulerAngles.y);

        public void Grab(int playerId)
        {
            Holder = playerId;
            roll = rollVelocity = 0;
            lastYaw = playerYaw(playerId);
            velocity = Vector3.zero;
            lastFeet = playerPosition(playerId);
            SetPushed(true);
        }

        /// <summary>Tezgâh gibi sabit, sert bir şey var mı? Arazi buna girmez; onu yükseklik halleder.</summary>
        bool Solid(Vector3 point)
        {
            int count = Physics.OverlapSphereNonAlloc(point, 0.4f, hits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (hits[i].attachedRigidbody == null && !(hits[i] is CharacterController) && hits[i].GetComponentInParent<VoxelTerrain>() == null)
                    return true;
            return false;
        }

        static Vector3 Nose(Vector3 feet, Vector3 forward) => feet + forward * (Reach + WheelZ * 0.7f) + Vector3.up * 0.6f;

        /// <summary>İten oyuncunun hızından, arabayı engelin içine sokacak bileşeni çıkarır.</summary>
        public Vector3 Constrain(Vector3 move, float dt)
        {
            if (!Pushed) return move;
            var forward = Quaternion.Euler(0, playerYaw(Holder), 0) * Vector3.forward;
            float into = Vector3.Dot(move, forward);
            if (into <= 0 || !Solid(Nose(playerPosition(Holder) + move * dt, forward))) return move;
            return move - forward * into;
        }

        public void Release()
        {
            if (!Pushed) return;
            var back = Quaternion.Euler(0, playerYaw(Holder), 0) * Vector3.back;
            var position = Body.position;
            // Engelin içinde bırakılırsa fizik fırlatmasın: oyuncuya doğru geri çek.
            for (int i = 0; i < 12 && Solid(position - back * (WheelZ * 0.7f) + Vector3.up * 0.6f); i++)
                position += back * 0.15f;
            if (position != Body.position)
            {
                Body.position = transform.position = position;
                velocity = Vector3.zero;
            }
            Holder = -1;
            SetPushed(false);
            Body.linearVelocity = Vector3.ClampMagnitude(velocity, 3f);
            Body.angularVelocity = Vector3.zero;
        }

        /// <summary>Devirir: tutan bırakır, araba yana yuvarlanır.</summary>
        public void Tip(float side)
        {
            var forward = transform.forward;
            Release();
            Body.angularVelocity = forward * (-Mathf.Sign(side) * 4f);
            Body.linearVelocity += Vector3.up * 1f;
            Body.WakeUp();
        }

        void SetPushed(bool pushed)
        {
            if (!pushed) Holder = -1;
            Body.isKinematic = pushed;
            // İtilirken duruş araziden gelir; çarpışma oyuncuyu kendi arabasına takmasın.
            foreach (var c in colliders) c.enabled = !pushed;
        }

        float Ground(Vector3 point, float around)
        {
            var from = new Vector3(point.x, around + 1.2f, point.z);
            return terrain.World.Raycast(from, Vector3.down, 40f, out var hit) ? hit.y : 0f;
        }

        void FixedUpdate()
        {
            if (terrain == null || terrain.World == null) return;
            if (Pushed) Push(Time.fixedDeltaTime);
            else Rest(Time.fixedDeltaTime);
        }

        void Push(float dt)
        {
            var feet = playerPosition(Holder);
            float yaw = playerYaw(Holder);
            var turnTo = Quaternion.Euler(0, yaw, 0);
            var forward = turnTo * Vector3.forward;
            var right = turnTo * Vector3.right;
            var center = feet + forward * Reach;
            var wheel = center + forward * WheelZ;

            float ahead = Ground(wheel, feet.y);
            // Tekerlek çukura ya da uçurum kenarına gelirse araba elden kaçıp düşer.
            if (feet.y - ahead > 1.4f) { Tip(UnityEngine.Random.value - 0.5f); Spill(); return; }
            ahead = Mathf.Min(ahead, feet.y + 0.8f);

            float left = Mathf.Min(Ground(wheel - right * 0.4f, feet.y), feet.y + 0.8f);
            float rightGround = Mathf.Min(Ground(wheel + right * 0.4f, feet.y), feet.y + 0.8f);
            // Pozitif yatış sola (yerel +Z etrafında).
            float slope = Mathf.Atan2(rightGround - left, 0.8f) * Mathf.Rad2Deg;

            float fill = Mathf.Clamp01((float)(Cargo.Total / Cargo.Capacity));
            float turn = Mathf.Clamp(Mathf.DeltaAngle(lastYaw, yaw) / dt, -240f, 240f);
            lastYaw = yaw;
            var step = (feet - lastFeet) / dt;
            step.y = 0;
            lastFeet = feet;
            velocity = Vector3.Lerp(velocity, step, 0.2f);
            // Oyuncunun yürüyüş hızı: olduğu yerde dönmek arabayı devirmez.
            float speed = Mathf.Min(6f, velocity.magnitude);

            // Sağa dönerken yük dışarı, sola yatırır.
            float target = slope + turn * speed * 0.035f * fill;
            rollVelocity += ((target - roll) * 25f - rollVelocity * 7f) * dt;
            roll += rollVelocity * dt;
            if (fill > 0 && Mathf.Abs(roll) > Definition.tipAngle / Mathf.Lerp(0.7f, 1f, fill))
            {
                Tip(-roll);
                Spill();
                return;
            }
            roll = Mathf.Clamp(roll, -35f, 35f);

            float pitch = -Mathf.Atan2(ahead - feet.y, Reach + WheelZ) * Mathf.Rad2Deg;
            var rotation = Quaternion.Euler(pitch, yaw, 0) * Quaternion.Euler(0, 0, roll);
            var position = new Vector3(center.x, ahead - (rotation * new Vector3(0, 0, WheelZ)).y, center.z);
            float blend = 1f - Mathf.Exp(-30f * dt);
            Body.MovePosition(Vector3.Lerp(Body.position, position, blend));
            Body.MoveRotation(Quaternion.Slerp(Body.rotation, rotation, blend));
        }

        void Rest(float dt)
        {
            if (Cargo.Total > 0 && Vector3.Angle(transform.up, Vector3.up) > 55f) Spill();

            var p = Body.position;
            if (p.y < -3f) { Stand(start, startYaw); return; }
            // Altı kazılınca uyuyan araba havada kalmasın; üstüne kum akınca gömülmesin.
            if ((wake += dt) > 0.5f) { wake = 0; Body.WakeUp(); }
            if (terrain.World.Density((float3)(p + Vector3.up * 0.35f)) >= 0.6f)
            {
                Body.position = p + Vector3.up * 0.05f;
                Body.linearVelocity = Vector3.zero;
            }
        }

        void Spill()
        {
            if (Cargo.Total > 0) Spilled?.Invoke();
        }

        void Build(GameConfig config)
        {
            Body = gameObject.AddComponent<Rigidbody>();
            Body.mass = 25f;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            Body.centerOfMass = new Vector3(0, 0.35f, 0.05f);

            var metal = config.metalMaterial;
            var wood = config.woodMaterial;
            var root = transform;

            // Kasa: taban ve dört kenar.
            Part(PrimitiveType.Cube, new Vector3(0, 0.4f, 0.05f), new Vector3(0.62f, 0.05f, 0.85f), metal);
            Part(PrimitiveType.Cube, new Vector3(-0.37f, 0.58f, 0.05f), new Vector3(0.04f, 0.36f, 0.95f), metal).localRotation = Quaternion.Euler(0, 0, 14f);
            Part(PrimitiveType.Cube, new Vector3(0.37f, 0.58f, 0.05f), new Vector3(0.04f, 0.36f, 0.95f), metal).localRotation = Quaternion.Euler(0, 0, -14f);
            Part(PrimitiveType.Cube, new Vector3(0, 0.58f, 0.52f), new Vector3(0.78f, 0.36f, 0.04f), metal).localRotation = Quaternion.Euler(20f, 0, 0);
            Part(PrimitiveType.Cube, new Vector3(0, 0.58f, -0.4f), new Vector3(0.74f, 0.34f, 0.04f), metal).localRotation = Quaternion.Euler(-10f, 0, 0);

            var wheel = Part(PrimitiveType.Cylinder, new Vector3(0, 0.2f, WheelZ), new Vector3(0.4f, 0.06f, 0.4f), wood);
            wheel.localRotation = Quaternion.Euler(0, 0, 90f);
            foreach (float side in new[] { -1f, 1f })
            {
                Part(PrimitiveType.Cube, new Vector3(side * 0.1f, 0.3f, 0.5f), new Vector3(0.04f, 0.22f, 0.05f), metal).localRotation = Quaternion.Euler(35f, 0, 0);
                Part(PrimitiveType.Cube, new Vector3(side * 0.3f, 0.19f, -0.3f), new Vector3(0.05f, 0.4f, 0.05f), metal);
                Part(PrimitiveType.Cube, new Vector3(side * 0.32f, 0.45f, -0.45f), new Vector3(0.05f, 0.05f, 1.1f), wood).localRotation = Quaternion.Euler(8f, 0, 0);
            }

            load = SellPoint.Part(root, PrimitiveType.Sphere, Vector3.zero, Vector3.one, SandMaterial(config), false);

            var tray = gameObject.AddComponent<BoxCollider>();
            tray.center = new Vector3(0, 0.56f, 0.05f);
            tray.size = new Vector3(0.82f, 0.36f, 0.95f);
            var wheelCollider = gameObject.AddComponent<SphereCollider>();
            wheelCollider.center = new Vector3(0, 0.2f, WheelZ);
            wheelCollider.radius = 0.2f;
            wheelCollider.sharedMaterial = new PhysicsMaterial("Tekerlek") { dynamicFriction = 0.05f, staticFriction = 0.1f, frictionCombine = PhysicsMaterialCombine.Minimum };
            var grip = new PhysicsMaterial("Ayak") { dynamicFriction = 0.9f, staticFriction = 1f, frictionCombine = PhysicsMaterialCombine.Maximum };
            foreach (float side in new[] { -1f, 1f })
            {
                var leg = gameObject.AddComponent<BoxCollider>();
                leg.center = new Vector3(side * 0.3f, 0.2f, -0.3f);
                leg.size = new Vector3(0.08f, 0.4f, 0.08f);
                leg.sharedMaterial = grip;
            }
            colliders = GetComponents<Collider>();
        }

        Transform Part(PrimitiveType type, Vector3 position, Vector3 scale, Material material) =>
            SellPoint.Part(transform, type, position, scale, material, false);

        static Material SandMaterial(GameConfig config)
        {
            var sand = new Material(config.skinMaterial);
            sand.SetColor("_BaseColor", config.sand.color);
            return sand;
        }

        void Update()
        {
            float fill = Mathf.Clamp01((float)(Cargo.Total / Cargo.Capacity));
            load.gameObject.SetActive(fill > 0);
            load.localScale = new Vector3(0.66f, 0.04f + 0.5f * fill, 0.85f);
            load.localPosition = new Vector3(0, 0.44f + 0.16f * fill, 0.05f);
        }
    }
}
