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

            dust = Particles("Toz", config.dustMaterial, null, -0.05f, 1.4f);
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            debris = Particles("Kırıntı", config.debrisMaterial, cube.GetComponent<MeshFilter>().sharedMesh, 1.4f, 0.8f);
            Destroy(cube);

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
            hits.PlayOneShot(rock ? clink : thud, Mathf.Clamp(0.35f + size * 0.4f, 0.3f, 1f));
            player.Shake(r.tool.shake);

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
            for (int i = 0; i < 10; i++)
            {
                p.position = r.point + UnityEngine.Random.insideUnitSphere * size * 0.3f;
                p.velocity = (back + Vector3.up * 0.8f + UnityEngine.Random.insideUnitSphere) * (1f + size);
                p.startSize = Mathf.Clamp(size * 0.12f, 0.012f, 0.3f) * UnityEngine.Random.Range(0.5f, 1.3f);
                p.startColor = color * UnityEngine.Random.Range(0.75f, 1.1f);
                debris.Emit(p, 1);
            }
        }

        void OnFlow(List<float4> flow)
        {
            if (flow.Count == 0) return;
            var color = config.sand.color;
            var p = new ParticleSystem.EmitParams();
            int count = Mathf.Min(flow.Count, 6);
            float total = 0;
            for (int i = 0; i < flow.Count; i++) total += flow[i].w;
            for (int i = 0; i < count; i++)
            {
                var f = flow[UnityEngine.Random.Range(0, flow.Count)];
                p.position = (Vector3)f.xyz + UnityEngine.Random.insideUnitSphere * 0.2f;
                p.velocity = UnityEngine.Random.insideUnitSphere * 0.3f;
                p.startSize = UnityEngine.Random.Range(0.15f, 0.5f);
                p.startColor = new Color(color.r, color.g, color.b, 0.25f);
                dust.Emit(p, 1);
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
            main.maxParticles = 2000;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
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
