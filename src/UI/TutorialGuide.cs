// Nightflow - Tutorial Guide
// Decides which driving hint a player needs, and when it has been learned

using Unity.Mathematics;

namespace Nightflow.UI
{
    /// <summary>What the hints teach, in the order they are shown.</summary>
    public enum TutorialHint
    {
        None = -1,
        ChangeLane = 0,
        Accelerate = 1,
        ClosePass = 2,
        Brake = 3,
        Drift = 4,
        Siren = 5     // only while an emergency vehicle comes from behind
    }

    /// <summary>What the player and the car are doing this frame.</summary>
    public struct TutorialInput
    {
        /// <summary>The player drives: a run is on, with no menu, pause, crash or autopilot.</summary>
        public bool Driving;

        /// <summary>A lane change the player steered into.</summary>
        public bool ChangingLanes;

        public float Throttle;
        public float Brake;
        public bool Drifting;

        /// <summary>Forward speed (m/s).</summary>
        public float Speed;

        /// <summary>Close passes in this run.</summary>
        public int ClosePasses;

        /// <summary>An emergency vehicle comes from behind.</summary>
        public bool Siren;
    }

    /// <summary>
    /// Shows one hint at a time until the player has done what it says. What a
    /// player does without being told counts too, so those who know the game
    /// see next to nothing. A hint that is not followed makes way for the next
    /// one and comes back later, but not for ever: said three times is enough.
    /// </summary>
    public class TutorialGuide
    {
        public const int HintCount = 6;
        public const int AllLearned = (1 << HintCount) - 1;

        private const float StartDelay = 1.5f;      // seconds of driving before the first hint
        private const float ShowSeconds = 9f;
        private const float ReadSeconds = 3f;       // on screen for this long, a hint has been said
        private const float PraiseSeconds = 1f;
        private const float PauseSeconds = 2.5f;
        private const float IgnoredPauseSeconds = 6f;
        private const int MaxShowings = 3;

        private const float PedalPressed = 0.5f;
        private const float AccelerateSeconds = 1.5f;
        private const float BrakeSeconds = 0.3f;
        private const float SirenSeconds = 1f;      // a warning shorter than this taught nothing

        // The handbrake is advised below the first speed (m/s) and taken back
        // above the second: from about 40, it can cost the run
        private const float DriftAdviseSpeed = 36f;
        private const float DriftMaxSpeed = 38f;

        private float _timer;
        private int _next;
        private int _closePasses = -1;
        private float _throttleSeconds;
        private float _brakeSeconds;
        private float _sirenSeconds;
        private bool _said;     // the hint on screen has been counted

        /// <summary>One bit per hint that needs no showing any more.</summary>
        public int Learned { get; private set; }

        /// <summary>How often each hint has been said, two bits each.</summary>
        public int Showings { get; private set; }

        /// <summary>The hint on screen.</summary>
        public TutorialHint Current { get; private set; } = TutorialHint.None;

        /// <summary>Whether the hint on screen has just been followed.</summary>
        public bool Done { get; private set; }

        public TutorialGuide(int learned = 0, int showings = 0)
        {
            Restart(learned, showings);
        }

        /// <summary>Go on from what was saved.</summary>
        public void Restart(int learned, int showings)
        {
            Learned = learned & AllLearned;
            Showings = showings & ((1 << (2 * HintCount)) - 1);
            for (int hint = 0; hint < HintCount; hint++)
            {
                if (TimesSaid((TutorialHint)hint) >= MaxShowings) Learn((TutorialHint)hint);
            }

            _next = 0;
            Current = TutorialHint.None;
            Hide(StartDelay);
        }

        public bool Knows(TutorialHint hint) => (Learned & (1 << (int)hint)) != 0;

        private int TimesSaid(TutorialHint hint) => (Showings >> (2 * (int)hint)) & 3;

        /// <summary>One frame.</summary>
        /// <returns>True if there is progress to save.</returns>
        public bool Step(in TutorialInput input, float deltaTime)
        {
            int learnedBefore = Learned, showingsBefore = Showings;
            if (input.Driving)
            {
                Watch(input, deltaTime);
                ChooseHint(input, deltaTime);
            }
            else
            {
                Hide(StartDelay);
                _closePasses = -1;
                _throttleSeconds = _brakeSeconds = _sirenSeconds = 0f;
            }

            return Learned != learnedBefore || Showings != showingsBefore;
        }

        /// <summary>What does the player do of their own accord?</summary>
        private void Watch(in TutorialInput input, float deltaTime)
        {
            if (input.ChangingLanes)
                Learn(TutorialHint.ChangeLane);

            _throttleSeconds += input.Throttle > PedalPressed ? deltaTime : 0f;
            if (_throttleSeconds >= AccelerateSeconds)
                Learn(TutorialHint.Accelerate);

            _brakeSeconds += input.Brake > PedalPressed ? deltaTime : 0f;
            if (_brakeSeconds >= BrakeSeconds)
                Learn(TutorialHint.Brake);

            if (input.Drifting)
                Learn(TutorialHint.Drift);

            if (_closePasses >= 0 && input.ClosePasses > _closePasses)
                Learn(TutorialHint.ClosePass);
            _closePasses = input.ClosePasses;

            if (input.Siren)
            {
                _sirenSeconds += deltaTime;
            }
            else
            {
                // It is past, and the player is still driving
                if (_sirenSeconds >= SirenSeconds)
                    Learn(TutorialHint.Siren);
                _sirenSeconds = 0f;
            }
        }

        private void ChooseHint(in TutorialInput input, float deltaTime)
        {
            _timer -= deltaTime;

            if (Current != TutorialHint.None && !Done && Knows(Current))
            {
                Done = true;
                _timer = PraiseSeconds;
                return;
            }

            if (Current != TutorialHint.None && !Done && !_said && _timer <= ShowSeconds - ReadSeconds)
            {
                _said = true;
                Showings += 1 << (2 * (int)Current);
            }

            // Gone again before it could teach anything
            if (Current == TutorialHint.Siren && !Done && !input.Siren)
            {
                Hide(PauseSeconds);
                return;
            }

            // The siren does not wait for its turn
            if (input.Siren && !Knows(TutorialHint.Siren))
            {
                if (Current != TutorialHint.Siren) Show(TutorialHint.Siren);
                return;
            }

            if (Current != TutorialHint.None)
            {
                if (_timer <= 0f)
                {
                    Hide(Done ? PauseSeconds : IgnoredPauseSeconds);
                }
                else if (Current == TutorialHint.Drift && !Done && input.Speed > DriftMaxSpeed)
                {
                    Hide(PauseSeconds);
                }

                return;
            }

            if (_timer > 0f) return;

            for (int i = 0; i < (int)TutorialHint.Siren; i++)
            {
                int hint = (_next + i) % (int)TutorialHint.Siren;
                if (Knows((TutorialHint)hint)) continue;
                if (hint == (int)TutorialHint.Drift && input.Speed > DriftAdviseSpeed) continue;

                _next = hint + 1;
                Show((TutorialHint)hint);
                return;
            }
        }

        private void Learn(TutorialHint hint)
        {
            Learned |= 1 << (int)hint;
        }

        private void Show(TutorialHint hint)
        {
            LeaveHint();
            Current = hint;
            _timer = ShowSeconds;
        }

        private void Hide(float pause)
        {
            LeaveHint();
            Current = TutorialHint.None;
            _timer = pause;
        }

        // Whatever took it off the screen: said often enough is enough
        private void LeaveHint()
        {
            if (Current != TutorialHint.None && TimesSaid(Current) >= MaxShowings) Learn(Current);
            Done = false;
            _said = false;
        }
    }
}
