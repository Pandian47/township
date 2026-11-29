using System;

namespace TownBuilder.Domain
{
    public enum RunnerState
    {
        /// <summary>Sitting still (tail wag, played forwards and backwards).</summary>
        Sitting,
        /// <summary>Getting up on the spot.</summary>
        StandingUp,
        /// <summary>First strides: the speed builds up from 0.</summary>
        Starting,
        /// <summary>Running at full speed; the run loop's frame rate follows the speed.</summary>
        Running,
        /// <summary>Near the end of the street: slowing down (the legs slow with it) until the stride reaches the stop pose.</summary>
        Stopping,
        /// <summary>Sitting down on the spot (the stand-up frames backwards); then it turns round.</summary>
        SittingDown,
    }

    /// <summary>Settings for a <see cref="StreetRunner"/>. Distances are along the street, in world units.</summary>
    public sealed class RunnerSettings
    {
        public double PathLength;
        public double StartPosition;
        /// <summary>-1: first run towards position 0; +1: towards <see cref="PathLength"/>.</summary>
        public int StartDirection = -1;
        /// <summary>Frame rate of the sit, stand-up and start clips (already multiplied by the playback speed).</summary>
        public double FramesPerSecond = 24;
        /// <summary>Distance the ground moves under the paws per run-loop frame (measured from the art).</summary>
        public double StridePerFrame;
        /// <summary>Full running speed. The run loop is played at <c>RunSpeed / StridePerFrame</c> frames per second, so paws never slide.</summary>
        public double RunSpeed;
        public double SitSeconds = 2.5;
        /// <summary>Speed (share of <see cref="RunSpeed"/>) it slows to before stopping.</summary>
        public double SlowFactor = 0.5;
        public FrameClip Sit, StandUp, RunStart, Run;
        /// <summary>Run-loop frame closest to the standing pose: the run ends on it, then the stand-up frames play backwards.</summary>
        public int StopFrame = -1;
    }

    /// <summary>
    /// A character running up and down a straight street (v0.43.1, the street dog). Pure logic, stepped with the frame's delta time:
    /// sit → stand up → start (speeding up) → run → slow down near the end → stop on the stride closest to standing → sit down →
    /// turn round → sit → … and back the other way.
    ///
    /// Paws stay planted: while running, every frame of the run loop moves the character exactly <see cref="RunnerSettings.StridePerFrame"/>
    /// (the frame rate is derived from the speed, not the other way round), and it never moves while sitting or standing up.
    /// Frame changes are counted in fractions of a frame, so speed and animation do not depend on the device's frame rate.
    /// </summary>
    public sealed class StreetRunner
    {
        private readonly RunnerSettings _s;
        private double _phase;     // part of the current frame already shown (0..1)
        private double _sitTime;
        private int _sitStep = 1;  // +1 / -1 while the sit clip plays forwards / backwards
        private bool _slowEnough;

        public RunnerState State { get; private set; } = RunnerState.Sitting;
        /// <summary>Distance along the street, 0..<see cref="RunnerSettings.PathLength"/>.</summary>
        public double Position { get; private set; }
        /// <summary>-1 or +1: the way it runs next (it turns round while sitting at an end).</summary>
        public int Direction { get; private set; }
        public double Speed { get; private set; }
        /// <summary>Index into the animation's frames.</summary>
        public int Frame { get; private set; }
        /// <summary>How many times it has turned round at an end.</summary>
        public int Turns { get; private set; }

        public RunnerSettings Settings => _s;

        /// <summary>Distance from where the run starts slowing down to where it stops at most (two run loops' worth).</summary>
        public double BrakingDistance => 2 * (_s.Run.Count + 1) * _s.StridePerFrame;

        public StreetRunner(RunnerSettings settings)
        {
            _s = settings ?? throw new ArgumentNullException(nameof(settings));
            if (_s.PathLength < 0) throw new ArgumentOutOfRangeException(nameof(settings), "PathLength");
            if (_s.StridePerFrame <= 0) throw new ArgumentOutOfRangeException(nameof(settings), "StridePerFrame must be measured (> 0).");
            if (_s.RunSpeed <= 0) throw new ArgumentOutOfRangeException(nameof(settings), "RunSpeed");
            if (_s.FramesPerSecond <= 0) throw new ArgumentOutOfRangeException(nameof(settings), "FramesPerSecond");
            Position = Math.Max(0, Math.Min(_s.PathLength, _s.StartPosition));
            Direction = _s.StartDirection < 0 ? -1 : 1;
            Frame = _s.Sit.First;
        }

        /// <summary>Distance left to the end it is heading for.</summary>
        public double Remaining => Direction < 0 ? Position : _s.PathLength - Position;

        /// <summary>Frames per second right now: the clip rate, or (running) the rate that matches the speed.</summary>
        public double FrameRate => State == RunnerState.Running || State == RunnerState.Stopping
            ? Speed / _s.StridePerFrame
            : _s.FramesPerSecond;

        /// <summary>Advances by <paramref name="seconds"/> (the frame's delta time).</summary>
        public void Step(double seconds)
        {
            if (seconds <= 0) return;
            // Long frames (a hitch) are cut into short steps so no state is skipped.
            while (seconds > 0)
            {
                double dt = Math.Min(seconds, 0.02);
                seconds -= dt;
                StepOnce(dt);
            }
        }

        private void StepOnce(double dt)
        {
            if (State == RunnerState.Sitting) _sitTime += dt;

            // Speed for this step.
            switch (State)
            {
                case RunnerState.Starting:
                    // Builds up over the start clip (its drawings speed up too).
                    Speed = _s.RunSpeed * Math.Min(1.0, (Frame - _s.RunStart.First + _phase) / _s.RunStart.Count);
                    break;
                case RunnerState.Running:
                    Speed = _s.RunSpeed;
                    break;
                case RunnerState.Stopping:
                {
                    // Even deceleration over one run loop's distance, down to the slow speed.
                    double slow = _s.RunSpeed * _s.SlowFactor;
                    double distance = (_s.Run.Count + 1) * _s.StridePerFrame;
                    double decel = (_s.RunSpeed * _s.RunSpeed - slow * slow) / (2 * distance);
                    Speed = Math.Max(slow, Speed - decel * dt);
                    if (Speed <= slow + 1e-9) _slowEnough = true;
                    break;
                }
                default:
                    Speed = 0;
                    break;
            }

            // Move.
            if (Speed > 0)
            {
                Position += Direction * Speed * dt;
                if (Position <= 0 || Position >= _s.PathLength)
                {
                    // Reached the very end (only if the street is shorter than the braking distance): stop here.
                    Position = Math.Max(0, Math.Min(_s.PathLength, Position));
                    BeginSittingDown();
                    return;
                }
            }

            // Animate.
            _phase += dt * FrameRate;
            while (_phase >= 1)
            {
                _phase -= 1;
                Tick();
            }
        }

        private void Tick()
        {
            switch (State)
            {
                case RunnerState.Sitting:
                {
                    // Ready to get up once it has sat long enough and is back on the last sit frame (which leads into standing up).
                    if (Frame == _s.Sit.First + _s.Sit.Count - 1 && _sitTime >= _s.SitSeconds)
                    {
                        Enter(RunnerState.StandingUp, _s.StandUp.First);
                        return;
                    }

                    int next = Frame + _sitStep;
                    if (next > _s.Sit.First + _s.Sit.Count - 1 || next < _s.Sit.First)
                    {
                        _sitStep = -_sitStep;
                        next = Frame + _sitStep;
                    }

                    Frame = Math.Max(_s.Sit.First, Math.Min(_s.Sit.First + _s.Sit.Count - 1, next));
                    return;
                }
                case RunnerState.StandingUp:
                    if (Frame < _s.StandUp.First + _s.StandUp.Count - 1) Frame++;
                    else Enter(RunnerState.Starting, _s.RunStart.First);
                    return;
                case RunnerState.Starting:
                    if (Frame < _s.RunStart.First + _s.RunStart.Count - 1) Frame++;
                    else
                    {
                        Enter(RunnerState.Running, _s.Run.First);
                        Speed = _s.RunSpeed;
                        CheckBraking();
                    }

                    return;
                case RunnerState.Running:
                    Frame = NextRunFrame();
                    CheckBraking();
                    return;
                case RunnerState.Stopping:
                    if (_slowEnough && (Frame == _s.StopFrame || _s.StopFrame < 0))
                    {
                        BeginSittingDown();
                        return;
                    }

                    Frame = NextRunFrame();
                    return;
                case RunnerState.SittingDown:
                    if (Frame > _s.StandUp.First) Frame--;
                    else
                    {
                        // Seated again at the end: turn round, then sit for a while before running back.
                        Direction = -Direction;
                        Turns++;
                        _sitTime = 0;
                        _sitStep = -1; // the tail wag plays backwards from the last sit frame, then forwards
                        Enter(RunnerState.Sitting, _s.Sit.First + _s.Sit.Count - 1);
                    }

                    return;
            }
        }

        private int NextRunFrame()
        {
            int f = Frame + 1;
            return f >= _s.Run.First + _s.Run.Count ? _s.Run.First : f;
        }

        private void CheckBraking()
        {
            if (State == RunnerState.Running && Remaining <= BrakingDistance)
            {
                State = RunnerState.Stopping;
                _slowEnough = false;
            }
        }

        private void BeginSittingDown()
        {
            Speed = 0;
            Enter(RunnerState.SittingDown, _s.StandUp.First + _s.StandUp.Count - 1);
        }

        private void Enter(RunnerState state, int frame)
        {
            // The phase left over from the tick carries on into the new clip, so timing never depends on the step size.
            State = state;
            Frame = frame;
        }
    }
}
