// Nightflow - HUD Controller
// Handles score, speed, damage display, lane indicator, emergency warnings

using UnityEngine;
using UnityEngine.UIElements;
using Unity.Mathematics;
using System.Collections.Generic;
using Nightflow.Components;
using Nightflow.Input;
using Nightflow.Save;

namespace Nightflow.UI
{
    /// <summary>
    /// Manages the in-game HUD elements: score, multiplier, speed, damage,
    /// lane indicator, status indicators, and emergency warnings.
    /// </summary>
    public class HUDController
    {
        // The multiplier jumps up, stays there for a moment and goes back (s)
        private const float MultiplierFlashDuration = 0.35f;

        // Configuration (set from UIController SerializeFields)
        private float scoreAnimationSpeed;
        private float damageFlashDuration;
        private float warningFlashRate;
        private float[] speedTiers;

        private VisualElement hudRoot;

        // Score, multiplier and distance elements
        private Label scoreValue;
        private Label multiplierValue;
        private VisualElement multiplierFill;
        private Label distanceValue;

        // Damage indicator elements
        private VisualElement damageBarFill;
        private VisualElement damageIndicator;
        private VisualElement warningIndicator;
        private Label warningText;
        private List<VisualElement> damageZones = new List<VisualElement>();

        // Speedometer elements
        private VisualElement speedometer;
        private Label speedValue;
        private Label speedUnit;
        private VisualElement speedTierIndicator;
        private List<VisualElement> laneDots = new List<VisualElement>();

        // Status indicators
        private VisualElement autopilotIndicator;
        private Label autopilotText;
        private VisualElement boostIndicator;

        // Emergency arrows
        private VisualElement leftArrow;
        private VisualElement rightArrow;
        private VisualElement behindArrow;

        // Animation state
        private float displayedScore;
        private float damageFlashTimer;
        private float multiplierFlashTimer;

        // Cached state
        private float lastDamage;
        private int lastMultiplier;

        // Last values written to labels: text is only rebuilt when it changes,
        // so the HUD allocates nothing per frame (GC spikes are hitches)
        private int lastScoreShown = -1;
        private int lastMultiplierTenths = -1;
        private int lastDistanceHundredths = -1;
        private int lastSpeedShown = -1;
        private string lastSpeedUnit;
        private int lastSpeedTierMask = -1;
        private string lastWarningText;
        private string lastAutopilotText;
        private readonly List<VisualElement> speedTierDots = new List<VisualElement>();

        // Notification callback (wired by UIController)
        private System.Action<string, string, string> onShowNotification;

        public void Initialize(VisualElement root, float scoreAnimSpeed, float dmgFlashDur,
            float warnFlashRate, float[] tiers, System.Action<string, string, string> notificationCallback)
        {
            scoreAnimationSpeed = scoreAnimSpeed;
            damageFlashDuration = dmgFlashDur;
            warningFlashRate = warnFlashRate;
            speedTiers = tiers;
            onShowNotification = notificationCallback;

            hudRoot = root.Q<VisualElement>("hud-root");

            // Score, multiplier and distance
            scoreValue = root.Q<Label>("score-value");
            multiplierValue = root.Q<Label>("multiplier-value");
            multiplierFill = root.Q<VisualElement>("multiplier-fill");
            distanceValue = root.Q<Label>("distance-value");

            // Damage indicator
            damageIndicator = root.Q<VisualElement>("damage-indicator");
            damageBarFill = root.Q<VisualElement>("damage-bar-fill");
            warningIndicator = root.Q<VisualElement>("warning-indicator");
            warningText = root.Q<Label>("warning-text");

            var zones = root.Q<VisualElement>("damage-zones");
            if (zones != null)
            {
                zones.Query<VisualElement>(className: "damage-zone").ForEach(zone => damageZones.Add(zone));
            }

            // Speedometer
            speedometer = root.Q<VisualElement>("speedometer");
            speedValue = root.Q<Label>("speed-value");
            speedUnit = root.Q<Label>("speed-unit");
            speedTierIndicator = root.Q<VisualElement>("speed-tier-indicator");

            // Lane indicator
            var laneIndicator = root.Q<VisualElement>("lane-indicator");
            if (laneIndicator != null)
            {
                laneIndicator.Query<VisualElement>(className: "lane-dot").ForEach(dot => laneDots.Add(dot));
            }

            // Status indicators
            autopilotIndicator = root.Q<VisualElement>("autopilot-indicator");
            autopilotText = root.Q<Label>("autopilot-text");
            boostIndicator = root.Q<VisualElement>("boost-indicator");

            // Emergency arrows
            leftArrow = root.Q<VisualElement>("emergency-left");
            rightArrow = root.Q<VisualElement>("emergency-right");
            behindArrow = root.Q<VisualElement>("emergency-behind");
        }

        public void Update(UIState state, float deltaTime)
        {
            // First, so that a flash that starts below is on screen for one frame
            // at least, however long that frame takes
            UpdateAnimations(deltaTime);

            ApplyDisplaySettings();
            UpdateScore(state, deltaTime);
            UpdateMultiplier(state);
            UpdateDistance(state);
            UpdateSpeed(state);
            UpdateDamage(state);
            UpdateLaneIndicator(state.CurrentLane);
            UpdateStatusIndicators(state);

            // Nobody can act on a warning behind a menu or after a crash
            bool canAct = state.TakeoverAllowed;
            // Emergency vehicles only ever come from behind (angle 0)
            UpdateEmergencyWarnings(new float2(1, 0), canAct ? state.EmergencyDistance : float.MaxValue);
            UpdateWarningIndicator(state, canAct);
        }

        /// <summary>
        /// Applies the HUD choices from the settings screen. Checked every frame
        /// so Apply shows at once; the calls do nothing when nothing changed.
        /// </summary>
        private void ApplyDisplaySettings()
        {
            var saveManager = SaveManager.Instance;
            if (saveManager == null) return;

            var display = saveManager.GetSettings()?.Display;
            if (display == null) return;

            speedometer?.EnableInClassList("hidden", !display.ShowSpeedometer);
            damageIndicator?.EnableInClassList("hidden", !display.ShowDamageIndicator);

            // The sheet scales each panel towards its own corner of the screen
            hudRoot?.EnableInClassList("hud-small", display.HUDScale == HUDScale.Small);
            hudRoot?.EnableInClassList("hud-large", display.HUDScale == HUDScale.Large);
        }

        private void UpdateScore(UIState state, float deltaTime)
        {
            displayedScore = Mathf.Lerp(displayedScore, state.Score,
                1f - Mathf.Exp(-scoreAnimationSpeed * deltaTime));
            int shown = Mathf.RoundToInt(displayedScore);
            if (scoreValue != null && shown != lastScoreShown)
            {
                lastScoreShown = shown;
                scoreValue.text = shown.ToString("N0");
            }
        }

        private void UpdateMultiplier(UIState state)
        {
            if (multiplierValue != null)
            {
                // Halves count up: Mathf.RoundToInt makes both x1.5 and x2.5 a 2,
                // the steps from one speed tier to the next
                int currentMult = Mathf.FloorToInt(state.Multiplier + 0.5f);
                int tenths = Mathf.RoundToInt(state.Multiplier * 10f);
                if (tenths != lastMultiplierTenths)
                {
                    lastMultiplierTenths = tenths;
                    multiplierValue.text = $"x{state.Multiplier:F1}";
                }

                if (currentMult > lastMultiplier && lastMultiplier > 0)
                {
                    StartFlash(multiplierValue, ref multiplierFlashTimer, MultiplierFlashDuration);
                    if (state.MultiplierFlash)
                    {
                        // Without the number: the live one is right above the pop-up
                        onShowNotification?.Invoke("MULTIPLIER UP!", null, "bonus");
                    }
                }
                lastMultiplier = currentMult;
            }

            if (multiplierFill != null)
            {
                float fillPercent = state.RiskPercent * 100f;
                multiplierFill.style.width = new StyleLength(new Length(fillPercent, LengthUnit.Percent));
            }
        }

        private void UpdateDistance(UIState state)
        {
            int hundredths = Mathf.RoundToInt(state.DistanceKm * 100f);
            if (distanceValue != null && hundredths != lastDistanceHundredths)
            {
                lastDistanceHundredths = hundredths;
                distanceValue.text = $"{state.DistanceKm:F2} km";
            }
        }

        private void UpdateSpeed(UIState state)
        {
            string unit = SpeedDisplay.UnitLabel;
            if (speedUnit != null && unit != lastSpeedUnit)
            {
                lastSpeedUnit = unit;
                speedUnit.text = unit;
            }

            int speedShown = Mathf.RoundToInt(SpeedDisplay.UseMph ? state.SpeedMph : state.SpeedKmh);
            if (speedValue != null && speedShown != lastSpeedShown)
            {
                lastSpeedShown = speedShown;
                speedValue.text = speedShown.ToString();
            }

            if (speedometer != null)
            {
                if (state.SpeedTier >= 2)
                    speedometer.AddToClassList("boosted");
                else
                    speedometer.RemoveFromClassList("boosted");
            }

            UpdateSpeedTierIndicator(state.SpeedKmh);
        }

        private void UpdateSpeedTierIndicator(float speed)
        {
            if (speedTierIndicator == null || speedTiers == null) return;

            // Build the dots once (rebuilding them every frame allocated and
            // re-laid-out the HUD each frame)
            if (speedTierDots.Count != speedTiers.Length)
            {
                speedTierIndicator.Clear();
                speedTierDots.Clear();
                for (int i = 0; i < speedTiers.Length; i++)
                {
                    var tierDot = new VisualElement();
                    tierDot.AddToClassList("speed-tier-dot");
                    speedTierIndicator.Add(tierDot);
                    speedTierDots.Add(tierDot);
                }
                lastSpeedTierMask = -1;
            }

            int mask = 0;
            for (int i = 0; i < speedTiers.Length && i < 31; i++)
            {
                if (speed >= speedTiers[i])
                    mask |= 1 << i;
            }

            if (mask == lastSpeedTierMask)
                return;
            lastSpeedTierMask = mask;

            for (int i = 0; i < speedTierDots.Count; i++)
            {
                if ((mask & (1 << i)) != 0)
                    speedTierDots[i].AddToClassList("active");
                else
                    speedTierDots[i].RemoveFromClassList("active");
            }
        }

        private void UpdateDamage(UIState state)
        {
            int damageZoneMask = GetDamageZoneMask(state);
            float damagePercent = state.DamageTotal;

            if (damageBarFill != null)
            {
                damageBarFill.style.width = new StyleLength(new Length(damagePercent * 100f, LengthUnit.Percent));

                // Taking a class off and putting it back restyles the element,
                // so only touch the ones that change
                damageBarFill.EnableInClassList("critical", damagePercent > 0.75f);
                damageBarFill.EnableInClassList("warning", damagePercent > 0.5f && damagePercent <= 0.75f);
            }

            // Only hits add damage: even a light one, that hardly moves the bar, shows
            if (damagePercent > lastDamage)
                StartFlash(damageIndicator, ref damageFlashTimer, damageFlashDuration);
            lastDamage = damagePercent;

            for (int i = 0; i < damageZones.Count && i < 8; i++)
            {
                var zone = damageZones[i];
                bool isDamaged = (damageZoneMask & (1 << i)) != 0;
                bool isCritical = (damageZoneMask & (1 << (i + 8))) != 0;

                zone.EnableInClassList("critical", isCritical);
                zone.EnableInClassList("damaged", isDamaged && !isCritical);
            }
        }

        private int GetDamageZoneMask(UIState state)
        {
            int mask = 0;
            float threshold = 0.3f;
            float criticalThreshold = 0.7f;

            if (state.DamageFront > threshold || state.DamageLeft > threshold) mask |= 1;
            if (state.DamageFront > threshold || state.DamageRight > threshold) mask |= 2;
            if (state.DamageRear > threshold || state.DamageLeft > threshold) mask |= 4;
            if (state.DamageRear > threshold || state.DamageRight > threshold) mask |= 8;

            if (state.DamageFront > criticalThreshold || state.DamageLeft > criticalThreshold) mask |= 256;
            if (state.DamageFront > criticalThreshold || state.DamageRight > criticalThreshold) mask |= 512;
            if (state.DamageRear > criticalThreshold || state.DamageLeft > criticalThreshold) mask |= 1024;
            if (state.DamageRear > criticalThreshold || state.DamageRight > criticalThreshold) mask |= 2048;

            return mask;
        }

        private void UpdateLaneIndicator(int currentLane)
        {
            for (int i = 0; i < laneDots.Count; i++)
            {
                if (i == currentLane)
                    laneDots[i].AddToClassList("active");
                else
                    laneDots[i].RemoveFromClassList("active");
            }
        }

        private void UpdateStatusIndicators(UIState state)
        {
            if (autopilotIndicator != null)
            {
                autopilotIndicator.style.display = state.AutopilotActive ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (autopilotText != null && state.AutopilotActive)
            {
                // With no menu open the first control the player moves takes the
                // wheel and starts the run, and nothing else on screen says so
                bool touch = InputBindingManager.IsTouchUsed;
                string text = state.TakeoverNeedsRelease
                        ? touch ? "AUTOPILOT\nLIFT YOUR FINGERS FIRST" : "AUTOPILOT - LET GO OF THE CONTROLS FIRST"
                    : state.TakeoverAllowed
                        ? touch ? "AUTOPILOT\nTAP LEFT OR RIGHT TO DRIVE" : "AUTOPILOT - ACCELERATE OR STEER TO DRIVE"
                    : "AUTOPILOT";
                if (text != lastAutopilotText)
                {
                    lastAutopilotText = text;
                    autopilotText.text = text;
                }
            }

            boostIndicator?.EnableInClassList("hidden", state.SpeedTier < 2);
        }

        private void UpdateEmergencyWarnings(float2 direction, float distance)
        {
            bool hasEmergency = distance < 200f && distance > 0f;
            hudRoot?.EnableInClassList("siren", hasEmergency);

            if (!hasEmergency)
            {
                HideEmergencyArrows();
                return;
            }

            float angle = math.atan2(direction.y, direction.x);
            float degrees = math.degrees(angle);

            HideEmergencyArrows();

            bool shouldFlash = (Time.time * warningFlashRate) % 1f < 0.5f;

            if (degrees > -45f && degrees < 45f)
            {
                if (behindArrow != null)
                {
                    behindArrow.style.display = DisplayStyle.Flex;
                    SetArrowFlash(behindArrow, shouldFlash && distance < 100f);
                }
            }
            else if (degrees >= 45f && degrees < 135f)
            {
                if (leftArrow != null)
                {
                    leftArrow.style.display = DisplayStyle.Flex;
                    SetArrowFlash(leftArrow, shouldFlash && distance < 100f);
                }
            }
            else if (degrees <= -45f && degrees > -135f)
            {
                if (rightArrow != null)
                {
                    rightArrow.style.display = DisplayStyle.Flex;
                    SetArrowFlash(rightArrow, shouldFlash && distance < 100f);
                }
            }
        }

        private void HideEmergencyArrows()
        {
            if (leftArrow != null) leftArrow.style.display = DisplayStyle.None;
            if (rightArrow != null) rightArrow.style.display = DisplayStyle.None;
            if (behindArrow != null) behindArrow.style.display = DisplayStyle.None;
        }

        private void SetArrowFlash(VisualElement arrow, bool flash)
        {
            if (flash)
                arrow.AddToClassList("flash");
            else
                arrow.RemoveFromClassList("flash");
        }

        private void UpdateWarningIndicator(UIState state, bool canAct)
        {
            bool showWarning = canAct && (state.WarningPriority > 0 || state.PausePending);

            if (warningIndicator != null)
            {
                warningIndicator.EnableInClassList("hidden", !showWarning);

                if (showWarning && warningText != null)
                {
                    string text;
                    if (state.PausePending)
                        text = "PAUSE QUEUED";   // acknowledged: opens once the car is back in hand
                    else if (state.WarningPriority >= 3)
                        text = "EMERGENCY VEHICLE";
                    else if (state.TractionWarning)
                        text = state.TractionUsage > 1f ? "LOSING GRIP" : "TRACTION LIMIT";
                    else if (state.WarningPriority == 2 || state.CriticalDamage)
                        text = "CRITICAL DAMAGE";
                    else if (state.DamageTotal > 0.5f)
                        text = "HEAVY DAMAGE";
                    else
                        text = "HIGH RISK";

                    if (text != lastWarningText)
                    {
                        lastWarningText = text;
                        warningText.text = text;
                    }

                    if (state.WarningFlash)
                        warningIndicator.AddToClassList("flash");
                    else
                        warningIndicator.RemoveFromClassList("flash");
                }
            }
        }

        private void UpdateAnimations(float deltaTime)
        {
            UpdateFlash(damageIndicator, ref damageFlashTimer, deltaTime);
            UpdateFlash(multiplierValue, ref multiplierFlashTimer, deltaTime);
        }

        /// <summary>
        /// Gives the element its "flash" style for this long. The sheet says what
        /// that looks like and how it goes back to normal: Unity knows transitions,
        /// but no @keyframes.
        /// </summary>
        private static void StartFlash(VisualElement element, ref float timer, float duration)
        {
            if (element == null) return;

            element.AddToClassList("flash");
            timer = duration;
        }

        private static void UpdateFlash(VisualElement element, ref float timer, float deltaTime)
        {
            if (timer <= 0f) return;

            timer -= deltaTime;
            if (timer <= 0f)
                element.RemoveFromClassList("flash");
        }
    }

    /// <summary>
    /// Shows speeds in the unit chosen on the settings screen.
    /// </summary>
    public static class SpeedDisplay
    {
        private const float KmhPerMs = 3.6f;
        private const float MphPerKmh = 0.621371f;

        /// <summary>True when the player asked for miles per hour.</summary>
        public static bool UseMph
        {
            get
            {
                var saveManager = SaveManager.Instance;
                return saveManager != null &&
                       saveManager.GetSettings()?.Gameplay?.SpeedUnit == SpeedUnit.MPH;
            }
        }

        /// <summary>Unit suffix for the current setting.</summary>
        public static string UnitLabel => UseMph ? "mph" : "km/h";

        /// <summary>Speed with its unit, from km/h.</summary>
        public static string FormatKmh(float kmh)
        {
            return $"{Mathf.RoundToInt(UseMph ? kmh * MphPerKmh : kmh)} {UnitLabel}";
        }

        /// <summary>Speed with its unit, from m/s.</summary>
        public static string FormatMs(float metersPerSecond)
        {
            return FormatKmh(metersPerSecond * KmhPerMs);
        }
    }
}
