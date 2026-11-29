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
    [CreateAssetMenu(menuName = "TownBuilder/Character Animation", fileName = "CharacterAnimation")]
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
