// ============================================================================
// Nightflow - Audio Clip Collection
// ScriptableObject containing all game audio clips for easy management
// ============================================================================

using System.Collections.Generic;
using UnityEngine;

namespace Nightflow.Audio
{
    /// <summary>
    /// Recordings to use in place of the synthesized sounds. Every slot is
    /// optional: the game generates the sound of each one that is left empty
    /// (see SoundBank).
    ///
    /// Stereo clips are heard as they are (music, interface). Mono clips are in
    /// the world: in a tunnel they echo.
    ///
    /// Create via: Assets > Create > Nightflow > Audio Clip Collection
    /// </summary>
    [CreateAssetMenu(fileName = "AudioClipCollection", menuName = "Nightflow/Audio Clip Collection")]
    public class AudioClipCollection : ScriptableObject
    {
        [Header("=== ENGINE SOUNDS ===")]
        [Tooltip("Engine idle sound (low RPM, stationary)")]
        public AudioClip engineIdle;

        [Tooltip("Engine at low RPM (cruising)")]
        public AudioClip engineLowRPM;

        [Tooltip("Engine at mid RPM (accelerating)")]
        public AudioClip engineMidRPM;

        [Tooltip("Engine at high RPM (full throttle)")]
        public AudioClip engineHighRPM;

        [Tooltip("Crank speed (rpm) of the four engine recordings above: idle, low, mid, high. They are pitched up and down from there.")]
        public Vector4 engineRecordedRPM = new Vector4(950f, 2200f, 4200f, 6800f);

        [Tooltip("Tire rolling on road surface")]
        public AudioClip tireRoll;

        [Tooltip("Tire skidding/screeching")]
        public AudioClip tireSkid;

        [Tooltip("Wind rushing past at high speed")]
        public AudioClip windLoop;

        [Tooltip("A car going past, loudest 0.3 seconds in")]
        public AudioClip passBy;

        [Tooltip("Lane change whoosh")]
        public AudioClip laneChange;

        [Header("=== COLLISION SOUNDS ===")]
        [Tooltip("Light impact sounds (small bumps)")]
        public AudioClip[] lightImpacts;

        [Tooltip("Medium impact sounds (moderate collisions)")]
        public AudioClip[] mediumImpacts;

        [Tooltip("Heavy impact sounds (major crashes)")]
        public AudioClip[] heavyImpacts;

        [Tooltip("Metal scraping/grinding")]
        public AudioClip metalScrape;

        [Tooltip("Glass shattering")]
        public AudioClip glassShatter;

        [Header("=== SIREN SOUNDS ===")]
        [Tooltip("Police siren")]
        public AudioClip policeSiren;

        [Tooltip("Ambulance siren")]
        public AudioClip ambulanceSiren;

        [Tooltip("Fire engine siren and horn")]
        public AudioClip fireHorn;

        [Header("=== AMBIENT SOUNDS ===")]
        [Tooltip("Open road ambience (wind, distant cars)")]
        public AudioClip openRoadAmbience;

        [Tooltip("Distant traffic sounds")]
        public AudioClip distantTraffic;

        [Tooltip("Tunnel interior drone/reverb")]
        public AudioClip tunnelDrone;

        [Header("=== MUSIC ===")]
        [Tooltip("Base music layer (always playing)")]
        public AudioClip musicBase;

        [Tooltip("Low intensity music layer")]
        public AudioClip musicLowIntensity;

        [Tooltip("High intensity music layer (danger/speed). The three layers must be equally long")]
        public AudioClip musicHighIntensity;

        [Tooltip("Terminal/game over music")]
        public AudioClip musicTerminal;

        [Tooltip("Main menu music")]
        public AudioClip musicMenu;

        [Header("=== UI SOUNDS ===")]
        [Tooltip("Score tick/increment sound")]
        public AudioClip scoreTick;

        [Tooltip("Multiplier increased")]
        public AudioClip multiplierUp;

        [Tooltip("Multiplier lost/reset")]
        public AudioClip multiplierLost;

        [Tooltip("Damage warning beep")]
        public AudioClip damageWarning;

        [Tooltip("Near miss swoosh")]
        public AudioClip nearMiss;

        [Tooltip("Menu item selected")]
        public AudioClip menuSelect;

        [Tooltip("Menu back/cancel")]
        public AudioClip menuBack;

        [Tooltip("Game paused")]
        public AudioClip pauseSound;

        [Tooltip("Game resumed")]
        public AudioClip unpauseSound;

        [Tooltip("New high score achieved")]
        public AudioClip highScore;

        [Tooltip("Game over")]
        public AudioClip gameOver;

        /// <summary>
        /// Lists the slots without a recording. Returns how many there are.
        /// </summary>
        public int ValidateClips(out string[] missingClips)
        {
            var missing = new List<string>();
            foreach (var (slot, assigned) in Slots())
            {
                if (!assigned) missing.Add(slot);
            }
            missingClips = missing.ToArray();
            return missing.Count;
        }

        /// <summary>
        /// Gets the total number of clip slots (for progress tracking).
        /// </summary>
        public int TotalClipSlots
        {
            get
            {
                int count = 0;
                foreach (var _ in Slots()) count++;
                return count;
            }
        }

        /// <summary>
        /// Gets the number of assigned clips.
        /// </summary>
        public int AssignedClipCount => TotalClipSlots - ValidateClips(out _);

        private IEnumerable<(string slot, bool assigned)> Slots()
        {
            // Vehicle
            yield return ("engineIdle", engineIdle != null);
            yield return ("engineLowRPM", engineLowRPM != null);
            yield return ("engineMidRPM", engineMidRPM != null);
            yield return ("engineHighRPM", engineHighRPM != null);
            yield return ("tireRoll", tireRoll != null);
            yield return ("tireSkid", tireSkid != null);
            yield return ("windLoop", windLoop != null);
            yield return ("passBy", passBy != null);
            yield return ("laneChange", laneChange != null);

            // Collision
            yield return ("lightImpacts[]", lightImpacts != null && lightImpacts.Length > 0);
            yield return ("mediumImpacts[]", mediumImpacts != null && mediumImpacts.Length > 0);
            yield return ("heavyImpacts[]", heavyImpacts != null && heavyImpacts.Length > 0);
            yield return ("metalScrape", metalScrape != null);
            yield return ("glassShatter", glassShatter != null);

            // Siren
            yield return ("policeSiren", policeSiren != null);
            yield return ("ambulanceSiren", ambulanceSiren != null);
            yield return ("fireHorn", fireHorn != null);

            // Ambient
            yield return ("openRoadAmbience", openRoadAmbience != null);
            yield return ("distantTraffic", distantTraffic != null);
            yield return ("tunnelDrone", tunnelDrone != null);

            // Music
            yield return ("musicBase", musicBase != null);
            yield return ("musicLowIntensity", musicLowIntensity != null);
            yield return ("musicHighIntensity", musicHighIntensity != null);
            yield return ("musicTerminal", musicTerminal != null);
            yield return ("musicMenu", musicMenu != null);

            // UI
            yield return ("scoreTick", scoreTick != null);
            yield return ("multiplierUp", multiplierUp != null);
            yield return ("multiplierLost", multiplierLost != null);
            yield return ("damageWarning", damageWarning != null);
            yield return ("nearMiss", nearMiss != null);
            yield return ("menuSelect", menuSelect != null);
            yield return ("menuBack", menuBack != null);
            yield return ("pauseSound", pauseSound != null);
            yield return ("unpauseSound", unpauseSound != null);
            yield return ("highScore", highScore != null);
            yield return ("gameOver", gameOver != null);
        }
    }
}
