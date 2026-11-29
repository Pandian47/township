using TownBuilder.Domain;
using UnityEngine;

namespace TownBuilder
{
    /// <summary>
    /// Plays a <see cref="CharacterAnimation"/> on this object's <see cref="SpriteRenderer"/> (v0.43.0): the named clips one after
    /// the other, the last one looping (the dog: sit → stand up → start running → run).
    /// The frame shown is worked out from the elapsed time (<see cref="FrameSequence"/>), so it never drifts or stutters with the
    /// device's frame rate, and the sprite is only swapped when the frame changes. Every frame shares one pivot (the ground point),
    /// so the character never jumps. Purely cosmetic and self-contained: nothing else depends on it.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class SpriteSheetAnimator : MonoBehaviour
    {
        [SerializeField] private CharacterAnimation characterAnimation;
        [Tooltip("Clips played in this order; the last one loops if its clip is marked to loop.")]
        [SerializeField] private string[] sequence = { "sit", "stand_up", "run_start", "run" };
        [Tooltip("Animation speed in frames per second (the sheet was drawn for 24).")]
        [SerializeField, Min(1f)] private float framesPerSecond = 24f;
        [Tooltip("Multiplies the frame rate: 0.5 = half speed, 2 = double speed (0 pauses).")]
        [SerializeField, Min(0f)] private float playbackSpeed = 1f;
        [Tooltip("Size multiplier (1 = the size set by the importer's pixels per unit).")]
        [SerializeField, Min(0.01f)] private float scale = 1f;
        [Tooltip("Mirror the character left to right.")]
        [SerializeField] private bool flipX;
        [Tooltip("Seconds the first frame is held before the clips start playing.")]
        [SerializeField, Min(0f)] private float startDelaySeconds = 1f;
        [Tooltip("Restart the whole sequence after this many seconds (0 = never, the last clip loops for ever). Handy for testing.")]
        [SerializeField, Min(0f)] private float replayAfterSeconds;
        [Tooltip("Keep playing while the game is paused with Time.timeScale = 0.")]
        [SerializeField] private bool useUnscaledTime = true;

        private SpriteRenderer _renderer;
        private FrameSequence _sequence;
        private double _elapsed;
        private int _shownFrame = -1;

        public CharacterAnimation AnimationAsset => characterAnimation;
        public FrameSequence Sequence => _sequence;
        public float FramesPerSecond => framesPerSecond;
        public float PlaybackSpeed => playbackSpeed;
        public float Scale => scale;
        public float StartDelaySeconds => startDelaySeconds;

        /// <summary>Index into the animation's frames of the picture showing now (-1 before the first update).</summary>
        public int CurrentFrame => _shownFrame;

        /// <summary>Name of the clip playing now.</summary>
        public string CurrentClip { get; private set; } = "";

        public SpriteRenderer Renderer => _renderer != null ? _renderer : _renderer = GetComponent<SpriteRenderer>();

        private void Awake()
        {
            Build();
            Apply();
        }

        private void OnValidate()
        {
            ApplyLook();
            if (!Application.isPlaying) return;
            Build();
            Apply();
        }

        private void Update()
        {
            if (DrivenExternally) return;
            Step(useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime);
        }

        /// <summary>
        /// True while another component chooses the frames (the street dog's runner): this animator then only shows what it is told
        /// (<see cref="ShowFrame"/>) and keeps its settings (frame rate, playback speed, scale) for that component to read.
        /// </summary>
        public bool DrivenExternally { get; set; }

        public bool UsesUnscaledTime => useUnscaledTime;

        /// <summary>Shows frame <paramref name="index"/> of the animation (only swaps the sprite when it changes).</summary>
        public void ShowFrame(int index)
        {
            if (characterAnimation == null || Renderer == null || index == _shownFrame) return;
            var frames = characterAnimation.Frames;
            if (index < 0 || index >= frames.Count) return;
            _shownFrame = index;
            Renderer.sprite = frames[index];
        }

        /// <summary>Mirrors the character (facing) without touching the Inspector setting's meaning: true = mirrored from the art.</summary>
        public void SetMirrored(bool mirrored)
        {
            if (Renderer != null && Renderer.flipX != mirrored) Renderer.flipX = mirrored;
        }

        /// <summary>Advances the animation by <paramref name="seconds"/> of real time (Update, tests and editor previews).</summary>
        public void Step(float seconds)
        {
            if (_sequence == null) Build();
            _elapsed += Mathf.Max(0f, seconds) * playbackSpeed;
            if (replayAfterSeconds > 0f && _elapsed >= replayAfterSeconds * Mathf.Max(playbackSpeed, 0.0001f))
                _elapsed %= replayAfterSeconds * Mathf.Max(playbackSpeed, 0.0001f);
            Apply();
        }

        /// <summary>Starts again from the first frame of the first clip.</summary>
        [ContextMenu("Restart")]
        public void Restart()
        {
            _elapsed = 0;
            Apply();
        }

        /// <summary>Sets the settings from code (scene builder, tests).</summary>
        public void Configure(CharacterAnimation animationAsset, string[] clipOrder, float fps, float speed, float size, bool mirror,
            float startDelay = 1f, float replayAfter = 0f)
        {
            characterAnimation = animationAsset;
            sequence = clipOrder;
            framesPerSecond = Mathf.Max(1f, fps);
            playbackSpeed = Mathf.Max(0f, speed);
            scale = Mathf.Max(0.01f, size);
            flipX = mirror;
            startDelaySeconds = Mathf.Max(0f, startDelay);
            replayAfterSeconds = Mathf.Max(0f, replayAfter);
            _elapsed = 0;
            Build();
            Apply();
        }

        private void Build()
        {
            _sequence = characterAnimation != null && sequence != null ? characterAnimation.BuildSequence(sequence) : null;
            _shownFrame = -1;
            ApplyLook();
        }

        private void ApplyLook()
        {
            transform.localScale = new Vector3(scale, scale, 1f);
            if (Renderer != null) Renderer.flipX = flipX;
        }

        private void Apply()
        {
            if (_sequence == null || characterAnimation == null || Renderer == null) return;
            // The speed is applied to the clock in Step, so the delay is in animation time too.
            double t = _elapsed - startDelaySeconds;
            var step = t < 0 ? _sequence.At(0) : _sequence.AtTime(t, framesPerSecond);
            CurrentClip = _sequence.Clips[step.ClipIndex].Name;
            if (step.Frame == _shownFrame) return;
            _shownFrame = step.Frame;
            var frames = characterAnimation.Frames;
            if (_shownFrame >= 0 && _shownFrame < frames.Count) Renderer.sprite = frames[_shownFrame];
        }
    }
}
