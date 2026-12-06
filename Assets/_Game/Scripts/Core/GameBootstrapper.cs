using UnityEngine;
using UnityEngine.SceneManagement;

namespace TownBuilder
{
    /// <summary>
    /// Boot scene entry point: creates the GameRoot (services, save store) and opens the town,
    /// behind the loading screen (v0.45.0) when the scene has one. v0.45.24: there is no main menu any more;
    /// the Town scene continues the save, or starts a new town when there is none.
    /// </summary>
    public sealed class GameBootstrapper : MonoBehaviour
    {
        [SerializeField] private GameContent content;
        [SerializeField] private LoadingScreen loadingScreen;

        private void Start()
        {
            if (GameRoot.GetOrCreate(content) == null) return;
            if (loadingScreen != null) StartCoroutine(loadingScreen.Load(SceneNames.Town));
            else SceneManager.LoadScene(SceneNames.Town);
        }
    }
}
