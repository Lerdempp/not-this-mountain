using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace BDY
{
    /// <summary>Vuruş sesi, toz, kırıntı, kamera sarsıntısı ve akan kumun hışırtısı.</summary>
    public class DigFeedback : MonoBehaviour
    {
        const int Rate = 44100;

        PlayerController player;
        GameConfig config;
        ParticleSystem dust, debris;
        AudioSource hits, slide;
        AudioClip thud, clink;
        float flowing;

        public void Init(PlayerController player, GameAuthority authority, VoxelTerrain terrain, GameConfig config)
        {
            this.player = player;
            this.config = config;
            authority.Dug += OnDug;
            terrain.FlowTicked += OnFlow;
            terrain.FallTicked += OnFall;
            authority.RockHit += OnRockHit;

            dust = Particles("Toz", config.dustMaterial, null, -0.05f, 1.4f);
            debris = Particles("Kırıntı", config.debrisMaterial, Pebble(), 1.4f, 0.7f);

            thud = Noise("vuruş", 0.22f, 0.08f, 90f);
            clink = Noise("taş", 0.18f, 0.6f, 900f);
            hits = gameObject.AddComponent<AudioSource>();
            slide = gameObject.AddComponent<AudioSource>();
            slide.clip = Hiss();
            slide.loop = true;
            slide.volume = 0;
            slide.Play();
        }

        void OnDug(DigResult r)
        {
            if (r.volume <= 0) return;
            float size = Mathf.Pow(r.volume, 1f / 3f);
            bool rock = r.rockShare > 0.5f;
            var color = rock ? config.rock.color : config.sand.color;
            var back = -r.request.direction;

            hits.pitch = r.tool.soundPitch * UnityEngine.Random.Range(0.9f, 1.1f);
            // Arkadaşın vuruşu uzaklığa göre duyulur, bizim ekranı sallamaz.
            bool mine = r.request.playerId == 0;
            float near = mine ? 1f : Mathf.Clamp01(1f - Vector3.Distance(player.transform.position, r.point) / 40f);
            hits.PlayOneShot(rock ? clink : thud, near * Mathf.Clamp(0.35f + size * 0.4f, 0.3f, 1f));
            if (mine) player.Shake(r.tool.shake);

            var p = new ParticleSystem.EmitParams();
            for (int i = 0; i < 8; i++)
            {
                p.position = r.point + UnityEngine.Random.insideUnitSphere * size * 0.5f;
                p.velocity = (back + UnityEngine.Random.insideUnitSphere) * (0.3f + size * 0.6f);
                p.startSize = Mathf.Min(2.5f, 0.12f + size * UnityEngine.Random.Range(0.5f, 1.1f));
                p.startColor = new Color(color.r, color.g, color.b, size > 2f ? 0.25f : 0.45f);
                dust.Emit(p, 1);
            }
            // Küçük izler voxelde az görünür; kırıntılar vuruşu belli eder.
            for (int i = 0; i < 24; i++)
            {
                var at = r.point + UnityEngine.Random.insideUnitSphere * size * 0.3f;
                var velocity = (back + Vector3.up * 0.8f + UnityEngine.Random.insideUnitSphere) * (1f + size);
                Grain(at, velocity, Mathf.Clamp(size * 0.025f, 0.01f, 0.04f), color);
            }
        }

        /// <summary>Dönerek düşen küçük, köşeli tanecik. Büyük parça ekranda bozuk görüntü gibi durur.</summary>
        void Grain(Vector3 position, Vector3 velocity, float grain, Color color, float lifetime = 0f)
        {
            var p = new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startSize = grain * UnityEngine.Random.Range(0.5f, 1.3f),
                startColor = color * UnityEngine.Random.Range(0.75f, 1.05f),
                rotation3D = UnityEngine.Random.rotation.eulerAngles,
                angularVelocity3D = UnityEngine.Random.insideUnitSphere * 540f,
            };
            if (lifetime > 0f) p.startLifetime = lifetime;
            debris.Emit(p, 1);
        }

        /// <summary>Düzensiz sekiz yüzlü; küp gibi okunmaz.</summary>
        static Mesh Pebble()
        {
            Vector3[] tips =
            {
                new Vector3(0.6f, 0.05f, 0.1f), new Vector3(-0.45f, -0.05f, 0f),
                new Vector3(0.05f, 0.35f, -0.05f), new Vector3(-0.1f, -0.3f, 0.05f),
                new Vector3(0f, 0.1f, 0.5f), new Vector3(0.1f, -0.05f, -0.4f),
            };
            var vertices = new Vector3[24];
            var triangles = new int[24];
            for (int face = 0; face < 8; face++)
            {
                int x = face & 1, y = (face >> 1) & 1, z = (face >> 2) & 1;
                bool mirrored = ((x + y + z) & 1) != 0;
                vertices[face * 3] = tips[x];
                vertices[face * 3 + 1] = tips[mirrored ? 4 + z : 2 + y];
                vertices[face * 3 + 2] = tips[mirrored ? 2 + y : 4 + z];
            }
            for (int i = 0; i < triangles.Length; i++) triangles[i] = i;
            var mesh = new Mesh { name = "Kırıntı", vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            return mesh;
        }

        /// <summary>İri kaya çarptı: gümbürtü ve toz; uzaktaki az duyulur.</summary>
        void OnRockHit(Vector3 point, float speed)
        {
            float near = Mathf.Clamp01(1f - Vector3.Distance(player.transform.position, point) / 60f);
            float force = Mathf.Clamp01(speed / 12f);
            hits.pitch = UnityEngine.Random.Range(0.45f, 0.6f);
            hits.PlayOneShot(clink, near * (0.3f + force * 0.7f));
            player.Shake(near * force);
            var color = config.sand.color;
            var p = new ParticleSystem.EmitParams();
            for (int i = 0; i < 4 + (int)(force * 10); i++)
            {
                p.position = point + UnityEngine.Random.insideUnitSphere * 0.8f;
                p.velocity = (Vector3.up + UnityEngine.Random.insideUnitSphere * 1.5f) * (0.5f + force);
                p.startSize = UnityEngine.Random.Range(0.6f, 1.6f);
                p.startColor = new Color(color.r, color.g, color.b, 0.3f);
                dust.Emit(p, 1);
            }
        }

        /// <summary>Asılı kumdan kopup yığına dökülen tanecikler.</summary>
        void OnFall(List<SandDrop> drops)
        {
            int count = Mathf.Min(drops.Count, 24);
            var p = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                var d = drops[UnityEngine.Random.Range(0, drops.Count)];
                var color = d.rubble ? config.rock.color : config.sand.color;
                // Tanecik yığına varınca söner: ömrü düşeceği yola göre.
                float life = Mathf.Clamp(Mathf.Sqrt(2f * d.drop / (9.81f * 1.4f)), 0.15f, 1.2f);
                for (int k = 0; k < 4; k++)
                    Grain((Vector3)d.from + UnityEngine.Random.insideUnitSphere * 0.12f,
                          Vector3.down * UnityEngine.Random.Range(1f, 2.5f) + UnityEngine.Random.insideUnitSphere * 0.25f,
                          0.04f, color, life);
                if (i % 6 != 0) continue;
                p.position = (Vector3)d.from + Vector3.down * d.drop;
                p.velocity = UnityEngine.Random.insideUnitSphere * 0.4f;
                p.startSize = UnityEngine.Random.Range(0.3f, 0.7f);
                p.startColor = new Color(color.r, color.g, color.b, 0.2f);
                dust.Emit(p, 1);
            }
            flowing = Mathf.Max(flowing, Mathf.Clamp01(drops.Count / 30f));
        }

        void OnFlow(List<float4> flow)
        {
            if (flow.Count == 0) return;
            var color = config.sand.color;
            float total = 0;
            for (int i = 0; i < flow.Count; i++) total += flow[i].w;
            // Büyük göçükte daha çok yerden dökülür.
            int count = Mathf.Min(flow.Count, 4 + Mathf.RoundToInt(total / 4000f), 24);
            var p = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                var f = flow[UnityEngine.Random.Range(0, flow.Count)];
                var at = (Vector3)f.xyz + UnityEngine.Random.insideUnitSphere * 0.3f;
                if (i % 3 == 0)
                {
                    p.position = at;
                    p.velocity = Vector3.down * 0.4f + UnityEngine.Random.insideUnitSphere * 0.3f;
                    p.startSize = UnityEngine.Random.Range(0.3f, 0.8f);
                    p.startColor = new Color(color.r, color.g, color.b, 0.22f);
                    dust.Emit(p, 1);
                }
                for (int k = 0; k < 5; k++)
                    Grain(at + UnityEngine.Random.insideUnitSphere * 0.25f,
                          Vector3.down * 0.8f + UnityEngine.Random.insideUnitSphere * 0.5f, 0.035f, color);
            }
            flowing = Mathf.Max(flowing, Mathf.Clamp01(total / 20000f));
        }

        void Update()
        {
            if (slide == null) return;
            flowing = Mathf.MoveTowards(flowing, 0, Time.deltaTime * 1.5f);
            slide.volume = Mathf.MoveTowards(slide.volume, flowing * 0.5f, Time.deltaTime * 2f);
        }

        ParticleSystem Particles(string name, Material material, Mesh mesh, float gravity, float lifetime)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.startLifetime = lifetime;
            main.startSpeed = 0;
            main.gravityModifier = gravity;
            main.maxParticles = 4000;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startRotation3D = mesh != null;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            if (mesh != null)
            {
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.mesh = mesh;
                renderer.alignment = ParticleSystemRenderSpace.World;
                renderer.enableGPUInstancing = false;
            }
            system.Play();
            return system;
        }

        /// <summary>Sönümlenen süzülmüş gürültü ve kısa bir ton: ses dosyası gerektirmez.</summary>
        static AudioClip Noise(string name, float length, float brightness, float tone)
        {
            var data = new float[(int)(Rate * length)];
            var random = new System.Random(name.Length * 7919);
            float low = 0;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate;
                low += ((float)random.NextDouble() * 2f - 1f - low) * brightness;
                float envelope = Mathf.Exp(-t * 22f) * Mathf.Min(1f, t * 600f);
                data[i] = Mathf.Clamp((low * 1.6f + Mathf.Sin(2f * Mathf.PI * tone * t) * 0.5f) * envelope, -1f, 1f);
            }
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip Hiss()
        {
            var data = new float[Rate];
            var random = new System.Random(42);
            float low = 0;
            for (int i = 0; i < data.Length; i++)
            {
                float white = (float)random.NextDouble() * 2f - 1f;
                low += (white - low) * 0.25f;
                data[i] = low * 0.5f;
            }
            var clip = AudioClip.Create("kum", data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
