using System.Collections;
using TMPro;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

namespace TownBuilder
{
    /// <summary>
    /// v0.45.0: the loading screen in the Boot scene. It loads the next scene in the background while the picture shows,
    /// fills the bar (see <see cref="LoadingProgress"/>), animates the dots after LOADING and opens the scene when full.
    /// v0.45.8: the loading video plays over the picture (the picture stays underneath until the first video frame is ready,
    /// and if the video can't play). The bar fills over the video's length, the title sways with the video's sign and fades
    /// out with the video; when the video ends the menu opens. Once the menu has loaded, a tap skips the rest.
    /// </summary>
    public sealed class LoadingScreen : MonoBehaviour
    {
        [Tooltip("The bar's fill (its right edge follows the progress).")]
        [SerializeField] private RectTransform barFill;
        [Tooltip("The LOADING text; dots are added after it.")]
        [SerializeField] private TMP_Text label;
        [SerializeField] private string labelText = "LOADING";
        [Tooltip("The screen stays at least this long, so the picture is seen on fast phones (without the video).")]
        [SerializeField, Min(0f)] private float minimumSeconds = 2.5f;
        [Tooltip("At most this share of the bar fills per second.")]
        [SerializeField, Min(0.1f)] private float fillPerSecond = 1.2f;
        [SerializeField, Min(0.1f)] private float dotsPerSecond = 2.5f;

        [Header("Video (v0.45.8)")]
        [SerializeField] private VideoPlayer video;
        [Tooltip("Shows the video (hidden until its first frame is ready).")]
        [SerializeField] private RawImage videoImage;
        [Tooltip("The title on the sign: it sways sideways with the video's sign.")]
        [SerializeField] private RectTransform signTitle;
        [Tooltip("Video time (s) → sideways sway of the sign, as a share of the picture's width.")]
        [SerializeField] private AnimationCurve signSway = AnimationCurve.Constant(0f, 1f, 0f);
        [Tooltip("Faded out with the video's fade to black (the title, LOADING and the bar).")]
        [SerializeField] private CanvasGroup[] fadeWithVideo = new CanvasGroup[0];
        [SerializeField] private float fadeStart = 8.6f, fadeEnd = 9.6f;
        [Tooltip("Once the next scene has loaded, a tap skips the rest of the video.")]
        [SerializeField] private bool tapToSkip = true;
        [Tooltip("v0.45.24: play the video's sound (at the Music volume). Off for now: the video plays silently. " +
                 "The scene builder sets this from LoadingScreenArt.VideoAudio.")]
        [SerializeField] private bool videoAudio;

        private RenderTexture _texture;
        private bool _videoFailed;

        public LoadingProgress Progress { get; private set; }

        /// <summary>True once the video shows (tests).</summary>
        public bool VideoShowing => videoImage != null && videoImage.enabled;

        /// <summary>True when the video's sound plays (tests).</summary>
        public bool VideoAudio => videoAudio;

        public bool HasVideo => video != null && video.clip != null && !_videoFailed;

        private float MinimumSeconds => HasVideo ? (float)video.clip.length : minimumSeconds;

        private void Awake()
        {
            if (videoImage != null) videoImage.enabled = false;
            if (video != null && video.clip != null)
            {
                _texture = new RenderTexture((int)video.clip.width, (int)video.clip.height, 0) { name = "LoadingVideo" };
                video.playOnAwake = false;
                video.isLooping = false;
                video.renderMode = VideoRenderMode.RenderTexture;
                video.targetTexture = _texture;
                video.audioOutputMode = videoAudio ? VideoAudioOutputMode.Direct : VideoAudioOutputMode.None;
                if (videoImage != null) videoImage.texture = _texture;
                video.errorReceived += (_, message) =>
                {
                    Debug.LogWarning($"[Loading] The video can't play ({message}); showing the picture.");
                    _videoFailed = true;
                };
                video.prepareCompleted += OnPrepared;
                video.Prepare();
            }

            Progress = new LoadingProgress(MinimumSeconds, fillPerSecond);
            Show(0f, 0f, 0f);
        }

        private void OnPrepared(VideoPlayer player)
        {
            if (_videoFailed) return;
            if (videoAudio)
                for (ushort t = 0; t < player.audioTrackCount; t++) player.SetDirectAudioVolume(t, AudioPreferences.MusicVolume);
            player.Play();
            if (videoImage != null) videoImage.enabled = true;
        }

        private void OnDestroy()
        {
            if (video != null) video.prepareCompleted -= OnPrepared;
            if (_texture != null) _texture.Release();
        }

        /// <summary>Loads <paramref name="sceneName"/> while the bar fills (and the video plays), then opens it.</summary>
        public IEnumerator Load(string sceneName)
        {
            Progress = new LoadingProgress(MinimumSeconds, fillPerSecond);
            var op = SceneManager.LoadSceneAsync(sceneName);
            if (op == null) yield break;
            op.allowSceneActivation = false;
            while (!Progress.Finished)
            {
                float loaded = LoadingProgress.FromUnityProgress(op.progress);
                // The video failed: no reason to wait for its length.
                if (_videoFailed && Progress.MinimumSeconds > minimumSeconds) Progress = Restarted(Progress);
                if (loaded >= 1f && Progress.Elapsed > 0.5f && tapToSkip && Tapped()) break;
                Progress.Step(Time.unscaledDeltaTime, loaded);
                float videoTime = VideoShowing && video.isPlaying ? (float)video.time : Progress.Elapsed;
                Show(Progress.Shown, Progress.Elapsed, videoTime);
                yield return null;
            }

            Show(1f, Progress.Elapsed, fadeEnd);
            op.allowSceneActivation = true;
        }

        private LoadingProgress Restarted(LoadingProgress old)
        {
            var p = new LoadingProgress(minimumSeconds, fillPerSecond);
            p.Step(old.Elapsed, old.Shown); // keep the time already shown (the bar never goes back)
            return p;
        }

        private static bool Tapped()
        {
            var pointer = Pointer.current;
            return pointer != null && pointer.press.wasPressedThisFrame;
        }

        private void Show(float share, float time, float videoTime)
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

            if (!HasVideo) return;
            if (signTitle != null && signTitle.parent is RectTransform picture)
            {
                var p = signTitle.anchoredPosition;
                p.x = signSway.Evaluate(videoTime) * picture.rect.width;
                signTitle.anchoredPosition = p;
            }

            float alpha = 1f - Mathf.InverseLerp(fadeStart, fadeEnd, videoTime);
            foreach (var g in fadeWithVideo)
                if (g != null) g.alpha = alpha;
        }
    }
}
