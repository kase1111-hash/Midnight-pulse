// ============================================================================
// Nightflow - Gamepad Rumble
// Lets a gamepad vibrate with the car
// ============================================================================

using UnityEngine;
using Unity.Entities;
using Nightflow.Components;
using Nightflow.Save;
using Nightflow.Systems;
using Nightflow.Tags;

namespace Nightflow.Input
{
    /// <summary>
    /// Feels what the car goes through (see Rumble) and passes it on to the
    /// gamepad while the player is driving with one. The VIBRATION setting turns
    /// it off. Racing wheels have ForceFeedbackController instead.
    /// </summary>
    public class GamepadRumble : MonoBehaviour
    {
        public static GamepadRumble Instance { get; private set; }

        private const float SmallestStep = 0.05f;   // changes smaller than this wait for the next repeat

        private EntityManager _entityManager;
        private EntityQuery _playerQuery;
        private EntityQuery _gameStateQuery;
        private bool _ecsInitialized;

        private Rumble _rumble;
        private bool _focused = true;
        private bool _wasCrashed;
        private float _sentStrong;
        private float _sentWeak;
        private float _nextRepeat;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
        }

        private void OnDisable()
        {
            Silence();
        }

        private void OnApplicationFocus(bool focused)
        {
            // The game goes on in the background, with the pad put down
            _focused = focused;
            if (!focused) Silence();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) Silence();
        }

        // After this frame's simulation: a collision is reported for one frame only
        private void LateUpdate()
        {
            if (!_ecsInitialized && !TryInitializeECS()) return;
            if (_playerQuery.IsEmpty || _gameStateQuery.IsEmpty) return;

            Entity player = _playerQuery.GetSingletonEntity();
            bool crashed = _entityManager.GetComponentData<CrashState>(player).IsCrashed;
            bool crashStarted = crashed && !_wasCrashed;
            _wasCrashed = crashed;

            if (!IsPlayerDriving(player, crashed))
            {
                Silence();
                return;
            }

            var collision = _entityManager.GetComponentData<CollisionEvent>(player);
            if (crashStarted)
                _rumble.Crash();
            else if (!crashed && collision.Occurred)
                _rumble.Hit(ImpactShake.Strength(collision.ImpactSpeed, collision.Severity));

            var controls = SaveManager.Instance.GetSettings().Controls;
            _rumble.Step(
                crashed ? 0f : _entityManager.GetComponentData<TractionState>(player).Usage,
                !crashed && _entityManager.GetComponentData<DriftState>(player).IsDrifting,
                controls.VibrationIntensity,
                Time.unscaledDeltaTime);
            Send(_rumble.Strong, _rumble.Weak);
        }

        /// <summary>
        /// Whether the player has the wheel, through a gamepad, and wants to
        /// feel it. The autopilot, menus and a pad lying on the desk next to the
        /// keyboard stay still.
        /// </summary>
        private bool IsPlayerDriving(Entity player, bool crashed)
        {
            if (!_focused) return false;

            var saveManager = SaveManager.Instance;
            if (saveManager == null || !saveManager.GetSettings().Controls.VibrationEnabled) return false;

            var bindings = InputBindingManager.Instance;
            if (bindings == null || bindings.DetectedInputMode != InputMode.Gamepad) return false;

            var game = _gameStateQuery.GetSingleton<GameState>();
            if (game.IsPaused || game.MenuVisible) return false;

            return crashed || !_entityManager.GetComponentData<Autopilot>(player).Enabled;
        }

        private void Send(float strong, float weak)
        {
            bool still = strong + weak <= 0f;
            if (still && _sentStrong + _sentWeak <= 0f) return;

            bool changed = Mathf.Abs(strong - _sentStrong) >= SmallestStep || Mathf.Abs(weak - _sentWeak) >= SmallestStep;
            if (!still && !changed && Time.unscaledTime < _nextRepeat) return;

            _sentStrong = strong;
            _sentWeak = weak;
            _nextRepeat = Time.unscaledTime + GamepadMotors.RepeatSeconds;
            GamepadMotors.Set(strong, weak);
        }

        private void Silence()
        {
            _rumble.Stop();
            Send(0f, 0f);
        }

        private bool TryInitializeECS()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return false;

            _entityManager = world.EntityManager;
            _playerQuery = _entityManager.CreateEntityQuery(
                typeof(PlayerVehicleTag),
                typeof(CollisionEvent),
                typeof(CrashState),
                typeof(TractionState),
                typeof(DriftState),
                typeof(Autopilot));
            _gameStateQuery = _entityManager.CreateEntityQuery(typeof(GameState));
            _ecsInitialized = true;
            return true;
        }
    }
}
