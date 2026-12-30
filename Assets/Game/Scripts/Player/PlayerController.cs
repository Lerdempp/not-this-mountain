using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BDY
{
    /// <summary>Birinci şahıs yürüme, koşma, zıplama, bakış ve kamera sarsıntısı.</summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        const float WalkSpeed = 3.5f, RunSpeed = 6.5f, JumpHeight = 1.1f, Gravity = -20f, Sensitivity = 0.08f;

        public Camera Eye { get; private set; }
        public VoxelTerrain Terrain;
        public bool InputEnabled = true;
        /// <summary>Taşınan yükün yavaşlatması.</summary>
        public float SpeedFactor = 1f;
        public float Yaw => yaw;
        public float Pitch => pitch;
        public bool Grounded => body.isGrounded;
        Vector3 dash;
        /// <summary>Kısa süreli atılma (roketli kürek).</summary>
        public void Dash(Vector3 velocity) => dash = velocity;
        /// <summary>Taşınan şeyin hareketi kısıtlaması (araba engele dayanınca).</summary>
        public System.Func<Vector3, Vector3> Constrain;

        CharacterController body;
        InputAction move, look, jump, run;
        float yaw, pitch, fall, shake;

        void Awake()
        {
            body = GetComponent<CharacterController>();
            body.height = 1.8f;
            body.radius = 0.35f;
            body.center = new Vector3(0, 0.9f, 0);
            body.stepOffset = 0.45f;
            body.slopeLimit = 50f;

            Eye = new GameObject("Kamera") { tag = "MainCamera" }.AddComponent<Camera>();
            Eye.transform.SetParent(transform, false);
            Eye.transform.localPosition = new Vector3(0, 1.6f, 0);
            Eye.nearClipPlane = 0.05f;
            Eye.farClipPlane = 600f;
            Eye.fieldOfView = 75f;
            Eye.gameObject.AddComponent<AudioListener>();

            move = new InputAction("Yürü");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            look = new InputAction("Bak", binding: "<Mouse>/delta");
            jump = new InputAction("Zıpla", binding: "<Keyboard>/space");
            run = new InputAction("Koş", binding: "<Keyboard>/leftShift");
        }

        void OnEnable() { move.Enable(); look.Enable(); jump.Enable(); run.Enable(); }
        void OnDisable() { move.Disable(); look.Disable(); jump.Disable(); run.Disable(); }

        public void Teleport(Vector3 position, float yawDegrees, float pitchDegrees)
        {
            body.enabled = false;
            transform.position = position;
            body.enabled = true;
            fall = 0;
            SetLook(yawDegrees, pitchDegrees);
        }

        public void SetLook(float yawDegrees, float pitchDegrees)
        {
            yaw = yawDegrees;
            pitch = pitchDegrees;
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            Eye.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
        }

        public void Shake(float amount) => shake = Mathf.Min(1.5f, Mathf.Max(shake, amount));

        void Update()
        {
            bool locked = InputEnabled && Cursor.lockState == CursorLockMode.Locked;
            if (locked)
            {
                var delta = look.ReadValue<Vector2>() * Sensitivity;
                yaw += delta.x;
                pitch = Mathf.Clamp(pitch - delta.y, -89f, 89f);
            }
            transform.rotation = Quaternion.Euler(0, yaw, 0);

            Vector2 input = locked ? move.ReadValue<Vector2>() : Vector2.zero;
            Vector3 velocity = transform.TransformDirection(new Vector3(input.x, 0, input.y)) * ((run.IsPressed() ? RunSpeed : WalkSpeed) * SpeedFactor);
            if (body.isGrounded && fall < 0) fall = -4f;
            if (body.isGrounded && locked && jump.WasPressedThisFrame()) fall = Mathf.Sqrt(-2f * Gravity * JumpHeight);
            fall += Gravity * Time.deltaTime;
            if (Constrain != null) velocity = Constrain(velocity);
            velocity += dash;
            dash = Vector3.MoveTowards(dash, Vector3.zero, 18f * Time.deltaTime);
            velocity.y = fall;
            body.Move(velocity * Time.deltaTime);
            Unbury();

            shake = Mathf.MoveTowards(shake, 0, Time.deltaTime * 4f);
            float t = Time.time * 30f;
            var jitter = new Vector3(Mathf.PerlinNoise(t, 0) - 0.5f, Mathf.PerlinNoise(0, t) - 0.5f, Mathf.PerlinNoise(t, t) - 0.5f) * (shake * 2.5f);
            Eye.transform.localRotation = Quaternion.Euler(pitch, 0, 0) * Quaternion.Euler(jitter);
        }

        // Ayağa akan kum oyuncuyu yukarı iter. Baş gömülürse GameAuthority başlangıca döndürür.
        void Unbury()
        {
            if (Terrain == null || Terrain.World == null) return;
            var p = transform.position;
            if (p.y < -0.5f) { Teleport(new Vector3(p.x, Terrain.World.hill.peak + 3f, p.z), yaw, pitch); return; }
            if (Terrain.World.Density((float3)(p + Vector3.up * 0.3f)) < 0.6f) return;
            body.enabled = false;
            transform.position = p + Vector3.up * Mathf.Min(3f * Time.deltaTime, 0.1f);
            body.enabled = true;
            fall = 0;
        }
    }
}
