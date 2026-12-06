using System;
using System.Collections.Generic;
using TownBuilder.Domain;
using UnityEngine;

namespace TownBuilder
{
    /// <summary>
    /// A character's sprite sheet animation (v0.43.0): its frames and the named clips cut from them.
    /// Made by <c>CharacterSheetImporter</c> from a source sprite sheet; every frame shares one size and one pivot (the point
    /// on the ground under the character), so swapping frames never moves the character. Played by <see cref="SpriteSheetAnimator"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Greenly/Character Animation", fileName = "CharacterAnimation")]
    public sealed class CharacterAnimation : ScriptableObject
    {
        [Serializable]
        public sealed class Clip
        {
            public string name;
            public int firstFrame;
            public int frameCount = 1;
            [Tooltip("Repeats for ever when it is the last clip played.")]
            public bool loop;
            [Tooltip("v0.45.32: root motion (rendered walkers' turns and stops): the pivot's screen offset of each frame from " +
                     "the first, in sheet pixels (y up). Empty = the clip plays on the spot.")]
            public float[] rootX = new float[0];
            public float[] rootY = new float[0];
            [Tooltip("v0.45.32: the walk frame this clip's first frame continues (-1 = any).")]
            public int enterWalkFrame = -1;
            [Tooltip("v0.45.32: the walk frame that follows this clip's last frame (-1 = the walk's first).")]
            public int exitWalkFrame = -1;

            /// <summary>v0.45.32: true when the clip carries root motion for every frame.</summary>
            public bool HasRootMotion => rootX != null && rootY != null && frameCount > 0 && rootX.Length >= frameCount && rootY.Length >= frameCount;

            /// <summary>
            /// v0.45.32: the root offset (sheet pixels) at <paramref name="frames"/> frames into the clip, between frames
            /// linearly; past the last frame it carries on at the last frame's speed (the walk takes over from there).
            /// </summary>
            public Vector2 RootAt(float frames)
            {
                if (!HasRootMotion) return Vector2.zero;
                int last = frameCount - 1;
                if (frames <= 0f) return R(0);
                if (frames >= last)
                {
                    var speed = last > 0 ? R(last) - R(last - 1) : Vector2.zero;
                    return R(last) + speed * (frames - last);
                }

                int k = Mathf.FloorToInt(frames);
                return Vector2.Lerp(R(k), R(k + 1), frames - k);
            }

            private Vector2 R(int i) => new Vector2(rootX[i], rootY[i]);
        }

        [SerializeField] private string id;
        [SerializeField] private Sprite[] frames = new Sprite[0];
        [SerializeField] private List<Clip> clips = new List<Clip>();
        [Tooltip("Frames per second the sheet was drawn for (players may override it).")]
        [SerializeField] private float framesPerSecond = 24f;
        [Tooltip("Measured by the importer: how far the ground moves under the character per frame of its looping run (atlas pixels). " +
                 "Moving this far per frame keeps the paws planted (no sliding).")]
        [SerializeField] private float runStridePixels;
        [Tooltip("Measured by the importer: the run frame closest to the standing pose, where a running character stops (-1 = none).")]
        [SerializeField] private int stopFrame = -1;

        public string Id => id;
        public IReadOnlyList<Sprite> Frames => frames;
        public IReadOnlyList<Clip> Clips => clips;
        public float FramesPerSecond => framesPerSecond;
        public float RunStridePixels => runStridePixels;
        public int StopFrame => stopFrame;

        /// <summary>Ground travelled per run frame in world units, at the sprites' own size (multiply by the object's scale).</summary>
        public float RunStrideWorld => frames.Length > 0 && frames[0] != null ? runStridePixels / frames[0].pixelsPerUnit : 0f;

        public bool TryGetClip(string clipName, out Clip clip)
        {
            clip = clips.Find(c => c.name == clipName);
            return clip != null;
        }

        /// <summary>The clips with these names, in this order (unknown names and clips outside the frame list are skipped).</summary>
        public FrameSequence BuildSequence(IEnumerable<string> clipNames)
        {
            var list = new List<FrameClip>();
            foreach (var n in clipNames)
            {
                if (!TryGetClip(n, out var c) || c.frameCount <= 0 || c.firstFrame < 0 || c.firstFrame + c.frameCount > frames.Length) continue;
                list.Add(new FrameClip(c.name, c.firstFrame, c.frameCount, c.loop));
            }

            return list.Count > 0 ? new FrameSequence(list) : null;
        }

#if UNITY_EDITOR
        public void EditorSet(string animationId, Sprite[] sprites, List<Clip> clipList, float fps, float stridePixels = 0f, int stop = -1)
        {
            runStridePixels = stridePixels;
            stopFrame = stop;
            id = animationId;
            frames = sprites;
            clips = clipList;
            framesPerSecond = fps;
        }
#endif
    }
}
