using UnityEditor;
using UnityEditor.SceneManagement;

namespace BDY.EditorTools
{
    /// <summary>Hangi sahne açık olursa olsun Play oyunu başlatır.</summary>
    [InitializeOnLoad]
    static class PlayFromGameScene
    {
        static PlayFromGameScene() => EditorApplication.delayCall += () =>
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Game/Kazma.unity");
    }
}
