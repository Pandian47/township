using System.Collections;
using TMPro;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TownBuilder
{
    /// <summary>
    /// v0.45.0: the loading screen in the Boot scene. It loads the next scene in the background while the picture shows,
    /// fills the bar (see <see cref="LoadingProgress"/>), animates the dots after LOADING and opens the scene when full.
    /// </summary>
    public sealed class LoadingScreen : MonoBehaviour
    {
        [Tooltip("The bar's fill (its right edge follows the progress).")]
        [SerializeField] private RectTransform barFill;
        [Tooltip("The LOADING text; dots are added after it.")]
        [SerializeField] private TMP_Text label;
        [SerializeField] private string labelText = "LOADING";
        [Tooltip("The screen stays at least this long, so the picture is seen on fast phones.")]
        [SerializeField, Min(0f)] private float minimumSeconds = 2.5f;
        [Tooltip("At most this share of the bar fills per second.")]
        [SerializeField, Min(0.1f)] private float fillPerSecond = 1.2f;
        [SerializeField, Min(0.1f)] private float dotsPerSecond = 2.5f;

        public LoadingProgress Progress { get; private set; }

        private void Awake()
        {
            Progress = new LoadingProgress(minimumSeconds, fillPerSecond);
            Show(0f, 0f);
        }

        /// <summary>Loads <paramref name="sceneName"/> while the bar fills, then opens it.</summary>
        public IEnumerator Load(string sceneName)
        {
            Progress = new LoadingProgress(minimumSeconds, fillPerSecond);
            var op = SceneManager.LoadSceneAsync(sceneName);
            if (op == null) yield break;
            op.allowSceneActivation = false;
            while (!Progress.Finished)
            {
                Progress.Step(Time.unscaledDeltaTime, LoadingProgress.FromUnityProgress(op.progress));
                Show(Progress.Shown, Progress.Elapsed);
                yield return null;
            }

            op.allowSceneActivation = true;
        }

        private void Show(float share, float time)
        {
            if (barFill != null)
            {
                var max = barFill.anchorMax;
                max.x = share;
                barFill.anchorMax = max;
            }

            if (label != null)
            {
                // Three dots that appear one by one; the hidden ones stay in place so the word does not move.
                int dots = (int)(time * dotsPerSecond) % 4;
                label.text = labelText + new string('.', dots) + (dots < 3 ? "<alpha=#00>" + new string('.', 3 - dots) : "");
            }
        }
    }
}
