using System.Collections.Generic;
using UnityEngine;

namespace BDY
{
    /// <summary>Katalogdan gelen kutuları gökten düşürür.</summary>
    public class DeliveryView : MonoBehaviour
    {
        const float Height = 25f, Size = 0.7f;

        GameAuthority authority;
        GameConfig config;
        readonly Dictionary<Delivery, Transform> boxes = new Dictionary<Delivery, Transform>();
        readonly List<Delivery> gone = new List<Delivery>();

        public void Init(GameAuthority authority, GameConfig config)
        {
            this.authority = authority;
            this.config = config;
        }

        void Update()
        {
            if (authority == null) return;
            foreach (var delivery in authority.Deliveries)
            {
                if (!boxes.TryGetValue(delivery, out var box)) boxes[delivery] = box = Build();
                float t = Mathf.Clamp01(1f - (delivery.landTime - Time.time) / GameAuthority.FallTime);
                box.position = delivery.position + Vector3.up * (Height * (1f - t * t));
            }

            gone.Clear();
            foreach (var delivery in boxes.Keys)
                if (!authority.Deliveries.Contains(delivery)) gone.Add(delivery);
            foreach (var delivery in gone)
            {
                Destroy(boxes[delivery].gameObject);
                boxes.Remove(delivery);
            }
        }

        Transform Build()
        {
            var root = new GameObject("Kutu").transform;
            root.SetParent(transform, false);
            SellPoint.Part(root, PrimitiveType.Cube, new Vector3(0, Size * 0.5f, 0), Vector3.one * Size, config.woodMaterial, false);
            SellPoint.Part(root, PrimitiveType.Cube, new Vector3(0, Size * 0.5f, 0), new Vector3(Size * 1.04f, Size * 0.1f, Size * 1.04f), config.metalMaterial, false);
            SellPoint.Part(root, PrimitiveType.Cube, new Vector3(0, Size * 0.5f, 0), new Vector3(Size * 0.1f, Size * 1.04f, Size * 1.04f), config.metalMaterial, false);
            return root;
        }
    }
}
