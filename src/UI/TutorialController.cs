// Nightflow - Tutorial Controller
// Shows the driving hints of TutorialGuide on the HUD

using UnityEngine;
using UnityEngine.UIElements;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Input;
using Nightflow.Save;
using Nightflow.Systems;
using Nightflow.Tags;

namespace Nightflow.UI
{
    /// <summary>
    /// Feeds TutorialGuide with what the car does and puts its hint on screen,
    /// with the controls the player really uses. What has been learned is saved;
    /// after the last hint the SHOW TUTORIALS setting turns itself off, and
    /// turning it on again starts over.
    /// </summary>
    public class TutorialController
    {
        private VisualElement panel;
        private Label titleLabel;
        private Label detailLabel;

        private EntityManager entityManager;
        private EntityQuery playerQuery;
        private EntityQuery gameStateQuery;

        private readonly TutorialGuide guide = new TutorialGuide();
        private int savedProgress = -1;    // -1: read it from the settings
        private int savedShowings;
        private TutorialHint shownHint = TutorialHint.None;
        private InputMode shownMode;

        public void Initialize(VisualElement root, EntityManager entityManager)
        {
            this.entityManager = entityManager;
            panel = root.Q<VisualElement>("tutorial-hint");
            titleLabel = root.Q<Label>("tutorial-title");
            detailLabel = root.Q<Label>("tutorial-detail");

            playerQuery = entityManager.CreateEntityQuery(
                typeof(PlayerVehicleTag),
                typeof(PlayerInput),
                typeof(SteeringState),
                typeof(DriftState),
                typeof(Velocity),
                typeof(CrashState),
                typeof(Autopilot),
                typeof(ScoreSession),
                typeof(ScoreSummary),
                typeof(EmergencyDetection));
            gameStateQuery = entityManager.CreateEntityQuery(typeof(GameState));
        }

        public void Update()
        {
            var saveManager = SaveManager.Instance;
            if (panel == null || saveManager == null || playerQuery.IsEmpty || gameStateQuery.IsEmpty) return;

            GameplaySettings settings = saveManager.GetSettings().Gameplay;
            if (!settings.Tutorials)
            {
                savedProgress = -1;
                Draw(TutorialHint.None, false);
                return;
            }

            // Loaded, reset or switched on again
            if (settings.TutorialProgress != savedProgress || settings.TutorialShowings != savedShowings)
            {
                savedProgress = settings.TutorialProgress;
                savedShowings = settings.TutorialShowings;
                guide.Restart(savedProgress, savedShowings);
            }

            if (guide.Step(ReadInput(), Time.deltaTime))
            {
                savedProgress = guide.Learned;
                savedShowings = guide.Showings;
                saveManager.SaveTutorialProgress(savedProgress, savedShowings);
            }

            Draw(guide.Current, guide.Done);

            // The last one is on screen until its time is up
            if (guide.Learned == TutorialGuide.AllLearned && guide.Current == TutorialHint.None)
                saveManager.FinishTutorials();
        }

        private TutorialInput ReadInput()
        {
            Entity player = playerQuery.GetSingletonEntity();
            var game = gameStateQuery.GetSingleton<GameState>();
            var input = entityManager.GetComponentData<PlayerInput>(player);

            bool driving = !game.IsPaused && !game.MenuVisible &&
                           entityManager.GetComponentData<ScoreSession>(player).Active &&
                           !entityManager.GetComponentData<Autopilot>(player).Enabled &&
                           !entityManager.GetComponentData<CrashState>(player).IsCrashed;

            return new TutorialInput
            {
                Driving = driving,
                // A blow from another car can push the car into the next lane too
                ChangingLanes = entityManager.GetComponentData<SteeringState>(player).ChangingLanes &&
                                math.abs(input.Steer) > VehicleDynamics.LaneChangeSteerThreshold,
                Throttle = input.Throttle,
                Brake = input.Brake,
                Drifting = input.Handbrake && entityManager.GetComponentData<DriftState>(player).IsDrifting,
                Speed = entityManager.GetComponentData<Velocity>(player).Forward,
                ClosePasses = entityManager.GetComponentData<ScoreSummary>(player).ClosePasses,
                Siren = entityManager.GetComponentData<EmergencyDetection>(player).WarningActive
            };
        }

        private void Draw(TutorialHint hint, bool done)
        {
            InputMode mode = InputBindingManager.Instance != null
                ? InputBindingManager.Instance.DetectedInputMode
                : InputMode.Keyboard;

            if (hint != TutorialHint.None && (hint != shownHint || mode != shownMode))
            {
                titleLabel.text = Title(hint);
                detailLabel.text = Detail(hint);
            }

            panel.EnableInClassList("hidden", hint == TutorialHint.None);
            panel.EnableInClassList("done", done);
            shownHint = hint;
            shownMode = mode;
        }

        private static string Title(TutorialHint hint)
        {
            if (InputBindingManager.IsTouchUsed)
                return TouchTitle(hint);

            return hint switch
            {
                TutorialHint.ChangeLane => $"{SteerControls()}: CHANGE LANE",
                TutorialHint.Accelerate => $"{Control(InputAction.Accelerate)}: SPEED UP",
                TutorialHint.ClosePass => "PASS OTHER CARS CLOSELY",
                TutorialHint.Brake => $"{Control(InputAction.Brake)}: BRAKE",
                TutorialHint.Drift => $"{Control(InputAction.Handbrake)} + {SteerControls()}: DRIFT",
                TutorialHint.Siren => "SIREN BEHIND YOU",
                _ => ""
            };
        }

        /// <summary>With the words that stand on the buttons of the screen.</summary>
        private static string TouchTitle(TutorialHint hint)
        {
            return hint switch
            {
                TutorialHint.ChangeLane => "TAP < OR >: CHANGE LANE",
                TutorialHint.Accelerate => "HOLD GAS: SPEED UP",
                TutorialHint.ClosePass => "PASS OTHER CARS CLOSELY",
                TutorialHint.Brake => "HOLD BRAKE: SLOW DOWN",
                TutorialHint.Drift => "HOLD E-BRAKE + STEER: DRIFT",
                TutorialHint.Siren => "SIREN BEHIND YOU",
                _ => ""
            };
        }

        private static string Detail(TutorialHint hint)
        {
            if (InputBindingManager.IsTouchUsed)
                return TouchDetail(hint);

            return hint switch
            {
                TutorialHint.ChangeLane => "Traffic and wrecks are in your way",
                TutorialHint.Accelerate => "The faster you drive, the faster you score",
                TutorialHint.ClosePass => "Steer towards a car right beside you for a bonus",
                TutorialHint.Brake => "It costs you half of your risk bonus",
                TutorialHint.Drift => "Only while you are slow: at speed the car spins",
                TutorialHint.Siren => "Hold your lane and let it pass",
                _ => ""
            };
        }

        /// <summary>Short enough for one line on a phone.</summary>
        private static string TouchDetail(TutorialHint hint)
        {
            return hint switch
            {
                TutorialHint.ChangeLane => "One tap is one lane, hold for more",
                TutorialHint.Accelerate => "The faster you drive, the faster you score",
                TutorialHint.ClosePass => "Steer towards a car beside you for a bonus",
                TutorialHint.Brake => "It costs you half of your risk bonus",
                TutorialHint.Drift => "Only while you are slow",    // the button for it is dim at speed
                TutorialHint.Siren => "Hold your lane and let it pass",
                _ => ""
            };
        }

        private static string SteerControls()
        {
            string left = Control(InputAction.SteerLeft), right = Control(InputAction.SteerRight);
            return left == right ? left : $"{left} / {right}";
        }

        private static string Control(InputAction action)
        {
            var bindings = InputBindingManager.Instance;
            return bindings != null
                ? bindings.GetControlName(action)
                : InputBindingManager.GetActionDisplayName(action);
        }
    }
}
