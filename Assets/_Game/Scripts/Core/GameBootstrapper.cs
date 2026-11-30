using UnityEngine;
using UnityEngine.SceneManagement;

namespace TownBuilder
{
    /// <summary>
    /// Boot scene entry point: creates the GameRoot (services, save store) and opens the main menu,
    /// behind the loading screen (v0.45.0) when the scene has one.
    /// </summary>
    public sealed class GameBootstrapper : MonoBehaviour
    {
        [SerializeField] private GameContent content;
        [SerializeField] private LoadingScreen loadingScreen;

        private void Start()
        {
            if (GameRoot.GetOrCreate(content) == null) return;
            if (loadingScreen != null) StartCoroutine(loadingScreen.Load(SceneNames.MainMenu));
            else SceneManager.LoadScene(SceneNames.MainMenu);
        }
    }
}
