using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BDY
{
    /// <summary>Yerdeki ve elde taşınan kapları gösterir; içindeki kum doldukça yükselir.</summary>
    public class CarrierView : MonoBehaviour
    {
        class Model
        {
            public Transform root, load;
            public float width, height;
        }

        GameAuthority authority;
        GameConfig config;
        PlayerController player;
        Material sand;
        readonly Dictionary<Carrier, Model> ground = new Dictionary<Carrier, Model>();
        readonly Dictionary<Carrier, Model> hands = new Dictionary<Carrier, Model>();

        public void Init(PlayerController player, GameAuthority authority, GameConfig config, Material sand)
        {
            this.player = player;
            this.authority = authority;
            this.config = config;
            this.sand = sand;
        }

        void LateUpdate()
        {
            if (authority == null) return;
            var held = authority.Held(0);
            player.SpeedFactor = held != null ? held.Definition.moveFactor : 1f;

            foreach (var carrier in authority.Carriers)
            {
                if (!ground.TryGetValue(carrier, out var model))
                {
                    ground[carrier] = model = Build(carrier.Definition, null, 1f);
                    hands[carrier] = BuildHeld(carrier.Definition);
                }
                model.root.gameObject.SetActive(carrier.OnGround);
                model.root.SetPositionAndRotation(carrier.Position, Quaternion.Euler(0, carrier.Yaw, 0));
                Fill(model, carrier.Cargo);

                var hand = hands[carrier];
                hand.root.gameObject.SetActive(carrier.Holder == 0);
                Fill(hand, carrier.Cargo);
            }
        }

        static void Fill(Model model, Cargo cargo)
        {
            float fill = Mathf.Clamp01((float)(cargo.Total / cargo.Capacity));
            model.load.gameObject.SetActive(fill > 0);
            float top = model.height * (0.1f + 0.85f * fill);
            model.load.localScale = new Vector3(model.width, 0.001f + top * 0.5f, model.width);
            model.load.localPosition = new Vector3(0, top * 0.5f, 0);
        }

        /// <summary>Kameranın önünde, küçültülmüş kopya.</summary>
        Model BuildHeld(ContainerDefinition definition)
        {
            bool basket = definition.visual == ContainerVisual.Basket;
            var model = Build(definition, player.Eye.transform, basket ? 0.3f : 0.4f);
            model.root.localPosition = basket ? new Vector3(-0.38f, -0.38f, 0.65f) : new Vector3(-0.3f, -0.3f, 0.55f);
            foreach (var renderer in model.root.GetComponentsInChildren<MeshRenderer>())
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            return model;
        }

        Model Build(ContainerDefinition definition, Transform parent, float scale)
        {
            var root = new GameObject(definition.displayName).transform;
            root.SetParent(parent != null ? parent : transform, false);
            root.localScale = Vector3.one * scale;
            var model = new Model { root = root };
            if (definition.visual == ContainerVisual.Basket)
            {
                Basket(root, 0.8f, 0.6f);
                model.width = 0.68f;
                model.height = 0.6f;
            }
            else
            {
                SellPoint.Bucket(root, 0.45f, config);
                model.width = 0.36f;
                model.height = 0.45f;
            }
            model.load = SellPoint.Part(root, PrimitiveType.Cylinder, Vector3.zero, Vector3.one, sand, false);
            if (parent != null) model.load.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            return model;
        }

        /// <summary>Aralıklı tahta çubuklar, iki çember ve karşılıklı iki kulp.</summary>
        void Basket(Transform root, float width, float height)
        {
            const int Sides = 16;
            float radius = width * 0.5f;
            SellPoint.Part(root, PrimitiveType.Cylinder, new Vector3(0, 0.02f, 0), new Vector3(width, 0.02f, width), config.woodMaterial, false);
            for (int i = 0; i < Sides; i++)
            {
                var turn = Quaternion.Euler(0, i * 360f / Sides, 0);
                var slat = SellPoint.Part(root, PrimitiveType.Cube, turn * new Vector3(0, height * 0.5f, radius),
                    new Vector3(radius * 0.22f, height, 0.025f), config.woodMaterial, false);
                slat.localRotation = turn;
                foreach (float y in new[] { height * 0.45f, height })
                {
                    var hoop = SellPoint.Part(root, PrimitiveType.Cube, turn * new Vector3(0, y, radius),
                        new Vector3(radius * 0.41f, 0.05f, 0.04f), config.woodMaterial, false);
                    hoop.localRotation = turn;
                }
            }
            foreach (float side in new[] { -1f, 1f })
                SellPoint.Part(root, PrimitiveType.Cube, new Vector3(side * (radius + 0.04f), height + 0.05f, 0),
                    new Vector3(0.04f, 0.12f, 0.22f), config.metalMaterial, false);
        }
    }
}
