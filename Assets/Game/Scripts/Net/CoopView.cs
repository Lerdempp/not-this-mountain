using System.Collections.Generic;
using UnityEngine;

namespace BDY
{
    /// <summary>Odadaki diğer oyuncuların bedeni, elindeki alet ve adı.</summary>
    public class CoopView : MonoBehaviour
    {
        const float Smoothing = 14f, JumpDistance = 8f, NameRange = 80f;
        static readonly Color[] Colors =
        {
            new Color(0.9f, 0.45f, 0.1f), new Color(0.15f, 0.5f, 0.85f), new Color(0.3f, 0.65f, 0.25f), new Color(0.75f, 0.25f, 0.6f),
        };

        class Body
        {
            public Transform root, head, tool;
            public int toolId = -1;
        }

        Game game;
        readonly Dictionary<ulong, Body> bodies = new Dictionary<ulong, Body>();
        readonly List<ulong> gone = new List<ulong>();
        GUIStyle label;

        public int Count => bodies.Count;

        public void Init(Game game)
        {
            this.game = game;
            game.Net.LocalPose = () => new PlayerPose
            {
                position = game.Player.transform.position,
                yaw = game.Player.Yaw,
                pitch = game.Player.Pitch,
                toolId = game.User.ToolId,
            };
        }

        void LateUpdate()
        {
            var net = game.Net;
            gone.Clear();
            foreach (var pair in bodies)
                if (!net.Players.ContainsKey(pair.Key)) gone.Add(pair.Key);
            foreach (ulong id in gone)
            {
                Destroy(bodies[id].root.gameObject);
                bodies.Remove(id);
            }

            float blend = 1f - Mathf.Exp(-Smoothing * Time.deltaTime);
            foreach (var player in net.Players.Values)
            {
                if (player.id == net.LocalId || !player.placed) continue;
                bool fresh = !bodies.TryGetValue(player.id, out var body);
                if (fresh) bodies[player.id] = body = Build(player.id);
                var pose = player.pose;
                // Başa dönen ya da ışınlanan oyuncu haritayı kayarak geçmesin.
                if (fresh || (body.root.position - pose.position).sqrMagnitude > JumpDistance * JumpDistance) body.root.position = pose.position;
                body.root.position = Vector3.Lerp(body.root.position, pose.position, blend);
                body.root.rotation = Quaternion.Slerp(body.root.rotation, Quaternion.Euler(0, pose.yaw, 0), blend);
                body.head.localRotation = Quaternion.Slerp(body.head.localRotation, Quaternion.Euler(pose.pitch, 0, 0), blend);
                if (body.toolId != pose.toolId) Hold(body, pose.toolId);
            }
        }

        Body Build(ulong id)
        {
            var config = game.Config;
            var cloth = new Material(config.skinMaterial);
            cloth.SetColor("_BaseColor", Colors[(int)(id % (ulong)Colors.Length)]);
            var body = new Body { root = new GameObject("Oyuncu " + id).transform };
            SellPoint.Part(body.root, PrimitiveType.Capsule, new Vector3(0, 0.72f, 0), new Vector3(0.6f, 0.72f, 0.45f), cloth, false);
            body.head = new GameObject("Baş").transform;
            body.head.SetParent(body.root, false);
            body.head.localPosition = new Vector3(0, 1.6f, 0);
            SellPoint.Part(body.head, PrimitiveType.Sphere, Vector3.zero, new Vector3(0.38f, 0.42f, 0.38f), config.skinMaterial, false);
            SellPoint.Part(body.head, PrimitiveType.Sphere, new Vector3(0, 0.1f, 0), new Vector3(0.46f, 0.3f, 0.46f), cloth, false);
            SellPoint.Part(body.head, PrimitiveType.Cube, new Vector3(0, 0.08f, 0.22f), new Vector3(0.3f, 0.03f, 0.18f), cloth, false);
            return body;
        }

        void Hold(Body body, int toolId)
        {
            body.toolId = toolId;
            if (body.tool != null) Destroy(body.tool.gameObject);
            var tool = game.Authority.Tool(toolId);
            if (tool == null) return;   // bilinmeyen alet: eli boş görünür
            body.tool = game.User.BuildModel(tool.visual, default, body.head);
            body.tool.localPosition = new Vector3(0.36f, -0.5f, 0.35f);
        }

        void OnGUI()
        {
            if (game.Settings.Shown || game.Catalog.Open) return;   // adlar menünün üstüne binmesin
            var eye = game.Player.Eye;
            // Adlar başka bilgisayardan gelir: biçim kodu çalıştırılmaz.
            label ??= new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleCenter, richText = false };
            if (game.Net.State == NetState.Client && !game.Sync.Ready)
                GUI.Label(new Rect(0, Screen.height * 0.4f, Screen.width, 24), $"Tepe alınıyor… %{game.Sync.Progress * 100:0}", label);
            foreach (var pair in bodies)
            {
                if (!game.Net.Players.TryGetValue(pair.Key, out var player)) continue;
                var at = eye.WorldToScreenPoint(pair.Value.root.position + Vector3.up * 2.15f);
                if (at.z < 0.5f || at.z > NameRange) continue;
                GUI.Label(new Rect(at.x - 150, Screen.height - at.y - 12, 300, 24), player.name, label);
            }
        }
    }
}
