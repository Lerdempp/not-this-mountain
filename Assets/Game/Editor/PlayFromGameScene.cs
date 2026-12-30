using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BDY.EditorTools
{
    /// <summary>Hangi sahne açık olursa olsun Play oyunu başlatır. Testler kendi sahnesiyle çalışır.</summary>
    [InitializeOnLoad]
    static class PlayFromGameScene
    {
        static PlayFromGameScene()
        {
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += Use;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.ExitingEditMode) return;
                // Test çalıştırıcısı "InitTestScene..." adlı geçici bir sahneyle Play'e girer.
                if (EditorSceneManager.GetActiveScene().name.StartsWith("InitTestScene"))
                    EditorSceneManager.playModeStartScene = null;
                else Use();
            };
        }

        static void Use() =>
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Game/Kazma.unity");
    }
}
