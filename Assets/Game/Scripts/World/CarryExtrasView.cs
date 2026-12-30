using System.Collections.Generic;
using UnityEngine;

namespace BDY
{
    /// <summary>Saçılan yığınları gösterir ve itilen arabanın yürüyüşü yavaşlatmasını uygular.</summary>
    public class CarryExtrasView : MonoBehaviour
    {
        GameAuthority authority;
        PlayerController player;
        Material sand;
        readonly Dictionary<Heap, Transform> heaps = new Dictionary<Heap, Transform>();
        readonly List<Heap> gone = new List<Heap>();

        public void Init(PlayerController player, GameAuthority authority, Material sand)
        {
            this.player = player;
            this.authority = authority;
            this.sand = sand;
            player.Constrain = move => authority.Pushing(0) ? authority.Barrow.Constrain(move, Time.deltaTime) : move;
        }

        void LateUpdate()
        {
            if (authority == null) return;
            player.SpeedFactor = authority.Pushing(0) ? authority.Barrow.Definition.moveFactor : 1f;

            foreach (var heap in authority.Heaps)
            {
                if (!heaps.TryGetValue(heap, out var model))
                    heaps[heap] = model = SellPoint.Part(transform, PrimitiveType.Sphere, Vector3.zero, Vector3.one, sand, false);
                float size = Mathf.Pow((float)heap.cargo.Total, 1f / 3f);
                model.position = heap.position;
                model.localScale = new Vector3(1.3f, 0.6f, 1.3f) * Mathf.Max(0.2f, size);
            }

            gone.Clear();
            foreach (var heap in heaps.Keys)
                if (!authority.Heaps.Contains(heap)) gone.Add(heap);
            foreach (var heap in gone)
            {
                Destroy(heaps[heap].gameObject);
                heaps.Remove(heap);
            }
        }
    }
}
