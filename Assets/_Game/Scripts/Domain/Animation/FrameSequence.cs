using System;
using System.Collections.Generic;

namespace TownBuilder.Domain
{
    /// <summary>One named run of frames in a sprite sheet animation (for example the dog's "sit" frames 0-19).</summary>
    public readonly struct FrameClip
    {
        public readonly string Name;
        public readonly int First;
        public readonly int Count;
        /// <summary>Only the last clip of a sequence can loop; it then repeats for ever.</summary>
        public readonly bool Loop;

        public FrameClip(string name, int first, int count, bool loop)
        {
            if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count), "A clip needs at least one frame.");
            if (first < 0) throw new ArgumentOutOfRangeException(nameof(first));
            Name = name ?? "";
            First = first;
            Count = count;
            Loop = loop;
        }
    }

    /// <summary>Which picture to show at a moment of a <see cref="FrameSequence"/>.</summary>
    public readonly struct FrameStep
    {
        public readonly int ClipIndex;
        /// <summary>Index into the animation's frame list.</summary>
        public readonly int Frame;
        /// <summary>True once a sequence without a looping clip has shown its last frame (it then holds that frame).</summary>
        public readonly bool Finished;

        public FrameStep(int clipIndex, int frame, bool finished)
        {
            ClipIndex = clipIndex;
            Frame = frame;
            Finished = finished;
        }
    }

    /// <summary>
    /// Clips played one after the other at a fixed frame rate (sit → stand up → start running → run, looping).
    /// The picture is a pure function of the elapsed time, so there is no drift and no skipped or doubled frame
    /// whatever the device's frame rate: frame n is shown from n / fps to (n + 1) / fps seconds.
    /// </summary>
    public sealed class FrameSequence
    {
        private readonly FrameClip[] _clips;
        private readonly long _framesBeforeLast;

        public FrameSequence(IEnumerable<FrameClip> clips)
        {
            if (clips == null) throw new ArgumentNullException(nameof(clips));
            _clips = new List<FrameClip>(clips).ToArray();
            if (_clips.Length == 0) throw new ArgumentException("A sequence needs at least one clip.", nameof(clips));
            for (int i = 0; i < _clips.Length - 1; i++) _framesBeforeLast += _clips[i].Count;
        }

        public IReadOnlyList<FrameClip> Clips => _clips;

        public bool Loops => _clips[_clips.Length - 1].Loop;

        /// <summary>Frames until the last clip starts (the part that plays once).</summary>
        public long IntroFrames => _framesBeforeLast;

        /// <summary>Frames in one pass of everything (the intro plus one pass of the last clip).</summary>
        public long FramesPerPass => _framesBeforeLast + _clips[_clips.Length - 1].Count;

        /// <summary>Which frame number is showing after <paramref name="seconds"/> at <paramref name="framesPerSecond"/>.</summary>
        public static long FrameNumberAt(double seconds, double framesPerSecond)
        {
            if (framesPerSecond <= 0 || seconds <= 0) return 0;
            // The small epsilon keeps exact frame boundaries (k / fps) on the new frame despite rounding.
            return (long)Math.Floor(seconds * framesPerSecond + 1e-6);
        }

        /// <summary>The picture for sequence frame number <paramref name="frameNumber"/> (0 = first frame of the first clip).</summary>
        public FrameStep At(long frameNumber)
        {
            if (frameNumber < 0) frameNumber = 0;
            long n = frameNumber;
            for (int i = 0; i < _clips.Length - 1; i++)
            {
                if (n < _clips[i].Count) return new FrameStep(i, _clips[i].First + (int)n, false);
                n -= _clips[i].Count;
            }

            int last = _clips.Length - 1;
            var clip = _clips[last];
            if (clip.Loop) return new FrameStep(last, clip.First + (int)(n % clip.Count), false);
            bool finished = n >= clip.Count - 1;
            return new FrameStep(last, clip.First + (int)Math.Min(n, clip.Count - 1), finished);
        }

        public FrameStep AtTime(double seconds, double framesPerSecond) => At(FrameNumberAt(seconds, framesPerSecond));
    }
}
