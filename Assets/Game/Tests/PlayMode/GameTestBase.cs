using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BDY.PlayTests
{
    /// <summary>Oyun sahnesini açar; oyuncu girdisi kapalıdır, her şey istek göndererek yapılır.</summary>
    public abstract class GameTestBase
    {
        protected Game game;
        protected GameAuthority authority;

        [UnitySetUp]
        public IEnumerator Open()
        {
            Game.SaveEnabled = false;   // testler oyuncunun kaydına dokunmaz
            SceneManager.LoadScene("Kazma");
            yield return null;
            yield return null;
            game = UnityEngine.Object.FindAnyObjectByType<Game>();
            Assert.IsNotNull(game, "Kazma sahnesinde Game yok");
            game.Player.InputEnabled = false;
            authority = game.Authority;
            yield return Wait();
        }

        protected static IEnumerator Wait(float seconds = 0.2f)
        {
            float until = Time.time + seconds;
            int frame = Time.frameCount + 3;
            while (Time.time < until || Time.frameCount < frame) yield return null;
        }

        /// <summary>Oyuncuyu koyar ve bir noktaya baktırır.</summary>
        protected IEnumerator Stand(Vector3 position, Vector3 lookAt)
        {
            var eye = lookAt - (position + Vector3.up * 1.6f);
            float yaw = Mathf.Atan2(eye.x, eye.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(eye.y, new Vector2(eye.x, eye.z).magnitude) * Mathf.Rad2Deg;
            game.Player.Teleport(position, yaw, pitch);
            yield return Wait();
        }

        protected IEnumerator Use()
        {
            authority.Submit(new UseRequest { playerId = 0 });
            yield return Wait();
        }

        protected IEnumerator Put()
        {
            var player = game.Player.transform;
            authority.Submit(new PutRequest { playerId = 0, position = player.position + player.forward });
            yield return Wait();
        }

        /// <summary>BDY_SHOTS tanımlıysa oyuncunun gördüğünü PNG olarak kaydeder (HUD hariç).</summary>
        protected IEnumerator Shot(string name)
        {
            var folder = Environment.GetEnvironmentVariable("BDY_SHOTS");
            if (string.IsNullOrEmpty(folder)) yield break;
            yield return null;
            var camera = game.Player.Eye;
            var target = new RenderTexture(1280, 720, 24);
            var previous = camera.targetTexture;
            camera.targetTexture = target;
            camera.Render();
            camera.targetTexture = previous;
            var active = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            RenderTexture.active = active;
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
            UnityEngine.Object.Destroy(image);
            target.Release();
        }
    }
}
