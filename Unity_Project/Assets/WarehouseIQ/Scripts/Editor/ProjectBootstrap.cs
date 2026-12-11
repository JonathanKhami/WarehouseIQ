using UnityEditor;
using UnityEditor.SceneManagement;

namespace WarehouseIQ.EditorTools
{
    /// <summary>
    /// First-open convenience: if the generated scene is missing (for example after deleting it),
    /// regenerate it and open it, so the project is always playable by pressing Play.
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectBootstrap
    {
        static ProjectBootstrap()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer) return;
                if (SceneBuilder.SceneExists()) return;
                SceneBuilder.BuildAll();
                EditorSceneManager.OpenScene(SceneBuilder.ScenePath);
            };
        }
    }
}
