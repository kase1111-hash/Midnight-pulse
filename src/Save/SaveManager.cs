// ============================================================================
// Nightflow - Save Manager
// Handles all persistent data operations: settings, high scores, ghost recordings
// ============================================================================

using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using Unity.Entities;
using Nightflow.Components;
using Nightflow.Config;
using Nightflow.Rendering;
using Nightflow.Utilities;

namespace Nightflow.Save
{
    /// <summary>
    /// Central save system managing all persistent data.
    /// Uses JSON files for main data and PlayerPrefs for quick settings access.
    /// </summary>
    public class SaveManager : MonoBehaviour
    {
        public static SaveManager Instance { get; private set; }

        [Header("Save Configuration")]
        [SerializeField] private bool autoSave = true;
        [SerializeField] private float autoSaveInterval = 60f;
        [SerializeField] private bool saveOnQuit = true;

        [Header("Debug")]
        [SerializeField] private bool debugLogging = false;

        // Current save data
        private NightflowSaveData saveData;
        private float autoSaveTimer;
        private bool isDirty;

        // File paths
        private string SaveDirectory => Path.Combine(Application.persistentDataPath, "Nightflow");
        private string MainSavePath => Path.Combine(SaveDirectory, "save.json");
        private string GhostDirectory => Path.Combine(SaveDirectory, "ghosts");
        private string BackupPath => Path.Combine(SaveDirectory, "save.backup.json");

        // Integrity
        private const string HMAC_SEPARATOR = "\n---HMAC---\n";

        // Constants
        private const string PREFS_MASTER_VOLUME = "nf_master_volume";
        private const string PREFS_MUSIC_VOLUME = "nf_music_volume";
        private const string PREFS_SFX_VOLUME = "nf_sfx_volume";
        private const string PREFS_FULLSCREEN = "nf_fullscreen";
        private const string PREFS_QUALITY = "nf_quality";
        private const string PREFS_SPEED_UNIT = "nf_speed_unit";

        // Events
        public event Action OnSaveCompleted;
        public event Action OnLoadCompleted;
        public event Action<HighScoreEntry> OnNewHighScore;
        public event Action<GhostRecording> OnGhostSaved;

        // ECS access
        private EntityManager entityManager;
        private EntityQuery audioConfigQuery;
        private EntityQuery cameraSettingsQuery;
        private bool ecsInitialized;
        private bool audioSettingsPending;
        private bool cameraSettingsPending;

        #region Unity Lifecycle

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            if (transform.parent == null)
                DontDestroyOnLoad(gameObject);

            EnsureDirectoriesExist();
            LoadAll();
        }

        private void Start()
        {
            TryInitializeECS();
            ApplySettingsToGame();
        }

        private void Update()
        {
            if (!ecsInitialized)
            {
                TryInitializeECS();
            }

            // The audio and camera entities appear a frame or more after this component
            if (audioSettingsPending)
            {
                ApplyAudioSettingsToECS();
            }

            if (cameraSettingsPending)
            {
                ApplyCameraSettingsToECS();
            }

            if (autoSave && isDirty)
            {
                autoSaveTimer += Time.unscaledDeltaTime;
                if (autoSaveTimer >= autoSaveInterval)
                {
                    SaveAll();
                    autoSaveTimer = 0f;
                }
            }
        }

        private void OnApplicationPause(bool pause)
        {
            if (pause && isDirty)
            {
                SaveAll();
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            // A closing browser tab raises neither pause nor quit
            if (!hasFocus && isDirty)
            {
                SaveAll();
            }
        }

        private void OnApplicationQuit()
        {
            if (saveOnQuit)
            {
                SaveAll();
            }
        }

        private void TryInitializeECS()
        {
            if (World.DefaultGameObjectInjectionWorld != null)
            {
                entityManager = World.DefaultGameObjectInjectionWorld.EntityManager;
                audioConfigQuery = entityManager.CreateEntityQuery(typeof(AudioConfig));
                cameraSettingsQuery = entityManager.CreateEntityQuery(typeof(CameraSettings));
                ecsInitialized = true;
            }
        }

        #endregion

        #region Directory Management

        private void EnsureDirectoriesExist()
        {
            try
            {
                if (!Directory.Exists(SaveDirectory))
                {
                    Directory.CreateDirectory(SaveDirectory);
                }
                if (!Directory.Exists(GhostDirectory))
                {
                    Directory.CreateDirectory(GhostDirectory);
                }
            }
            catch (Exception e)
            {
                Log.SystemError("SaveManager", $"Failed to create directories: {e.Message}");
            }
        }

        #endregion

        #region Save/Load All

        /// <summary>
        /// Save all data to disk.
        /// </summary>
        public void SaveAll()
        {
            if (saveData == null)
            {
                saveData = new NightflowSaveData();
            }

            saveData.LastSaveTimestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            try
            {
                // Create backup of existing save
                if (File.Exists(MainSavePath))
                {
                    File.Copy(MainSavePath, BackupPath, true);
                }

                // Save main data with HMAC integrity check
                // TODO: Consider async file writes to avoid frame hitches on slower storage
                string json = JsonUtility.ToJson(saveData, true);
                string hmac = ComputeHMAC(json);
                File.WriteAllText(MainSavePath, json + HMAC_SEPARATOR + hmac);

                // Also save critical settings to PlayerPrefs for quick access
                SaveSettingsToPrefs();

                isDirty = false;
                autoSaveTimer = 0f;

                Log.System("SaveManager", $"Saved to {MainSavePath}");

                OnSaveCompleted?.Invoke();
            }
            catch (Exception e)
            {
                Log.SystemError("SaveManager", $"Failed to save: {e.Message}");
            }
        }

        /// <summary>
        /// Load all data from disk.
        /// </summary>
        public void LoadAll()
        {
            try
            {
                if (File.Exists(MainSavePath))
                {
                    string raw = File.ReadAllText(MainSavePath);
                    string json = ExtractAndVerify(raw, "main save");
                    if (json != null)
                    {
                        saveData = JsonUtility.FromJson<NightflowSaveData>(json);
                        ValidateSaveData();
                        Log.System("SaveManager", $"Loaded from {MainSavePath}");
                    }
                    else
                    {
                        saveData = new NightflowSaveData();
                        Log.SystemWarn("SaveManager", "Main save failed integrity check, reset to defaults");
                    }
                }
                else
                {
                    // Try backup
                    if (File.Exists(BackupPath))
                    {
                        string raw = File.ReadAllText(BackupPath);
                        string json = ExtractAndVerify(raw, "backup");
                        if (json != null)
                        {
                            saveData = JsonUtility.FromJson<NightflowSaveData>(json);
                            ValidateSaveData();
                            Log.System("SaveManager", "Loaded from backup");
                        }
                        else
                        {
                            saveData = new NightflowSaveData();
                            Log.SystemWarn("SaveManager", "Backup save failed integrity check, reset to defaults");
                        }
                    }
                    else
                    {
                        // Create fresh save data
                        saveData = new NightflowSaveData();
                        LoadSettingsFromPrefs();

                        Log.System("SaveManager", "Created new save data");
                    }
                }

                // Load ghost recordings from separate files
                LoadGhostRecordings();

                OnLoadCompleted?.Invoke();
            }
            catch (Exception e)
            {
                Log.SystemError("SaveManager", $"Failed to load: {e.Message}");
                saveData = new NightflowSaveData();
            }
        }

        /// <summary>
        /// Reset all save data.
        /// </summary>
        public void ResetAll()
        {
            saveData = new NightflowSaveData();
            isDirty = true;
            SaveAll();
        }

        #endregion

        #region Settings

        /// <summary>
        /// Get current settings.
        /// </summary>
        public SettingsData GetSettings()
        {
            return saveData?.Settings ?? new SettingsData();
        }

        /// <summary>
        /// Update settings and apply to game.
        /// </summary>
        public void UpdateSettings(SettingsData settings)
        {
            if (saveData == null) saveData = new NightflowSaveData();

            saveData.Settings = settings;
            isDirty = true;

            ApplySettingsToGame();
            SaveAll();
        }

        /// <summary>Remember which driving hints have done their job.</summary>
        public void SaveTutorialProgress(int learned, int showings)
        {
            GameplaySettings gameplay = GetSettings().Gameplay;
            gameplay.TutorialProgress = learned;
            gameplay.TutorialShowings = showings;
            MarkDirty();
        }

        /// <summary>
        /// All hints have been learned: the setting turns itself off. Turned on
        /// again, it starts over.
        /// </summary>
        public void FinishTutorials()
        {
            GetSettings().Gameplay.SetTutorials(false);
            MarkDirty();
        }

        /// <summary>Remember what the player drives. The mode selection opens on it after the next start of the game.</summary>
        public void SaveLastPlayedMode(GameMode mode)
        {
            GameplaySettings gameplay = GetSettings().Gameplay;
            if (gameplay.LastPlayedMode == mode)
                return;

            gameplay.LastPlayedMode = mode;
            isDirty = true;
            autoSaveTimer = autoSaveInterval;   // with the next update: a browser tab can be closed at any time
        }

        /// <summary>
        /// Update audio settings specifically.
        /// </summary>
        public void UpdateAudioSettings(AudioSettings audio)
        {
            if (saveData == null) saveData = new NightflowSaveData();

            saveData.Settings.Audio = audio;
            isDirty = true;

            ApplyAudioSettingsToECS();
            SaveSettingsToPrefs();
        }

        /// <summary>
        /// Let the player hear audio settings that are not saved yet. Pass null
        /// to go back to the saved ones.
        /// </summary>
        public void PreviewAudioSettings(AudioSettings audio)
        {
            ApplyAudioSettingsToECS(audio);
        }

        /// <summary>
        /// Apply settings to the running game.
        /// </summary>
        private void ApplySettingsToGame()
        {
            var settings = GetSettings();

            ApplyAudioSettingsToECS();
            ApplyCameraSettingsToECS();

            #if !UNITY_WEBGL || UNITY_EDITOR
            // Display (in a browser the page sizes the canvas, and a full screen
            // request would wait for the first key press and then take over)
            if (settings.Display.Fullscreen != Screen.fullScreen ||
                settings.Display.ResolutionWidth != Screen.width ||
                settings.Display.ResolutionHeight != Screen.height)
            {
                Screen.SetResolution(
                    settings.Display.ResolutionWidth,
                    settings.Display.ResolutionHeight,
                    settings.Display.Fullscreen,
                    settings.Display.RefreshRate
                );
            }
            #endif

            GraphicsQuality.Apply(settings.Display.QualityLevel);

            // A browser always shows frames in step with the screen; without
            // V-sync Unity would only time them worse, by a timer
            bool vsync = settings.Display.VSync || Application.platform == RuntimePlatform.WebGLPlayer;
            QualitySettings.vSyncCount = vsync ? 1 : 0;
            Application.targetFrameRate = vsync ? -1 : settings.Display.TargetFrameRate;
        }

        /// <summary>
        /// Apply audio settings to ECS AudioConfig, where AudioManager reads them.
        /// </summary>
        private void ApplyAudioSettingsToECS(AudioSettings preview = null)
        {
            audioSettingsPending = !ecsInitialized || audioConfigQuery.IsEmpty;
            if (audioSettingsPending) return;

            var settings = preview ?? GetSettings().Audio;
            var entity = audioConfigQuery.GetSingletonEntity();
            var config = entityManager.GetComponentData<AudioConfig>(entity);

            config.MasterVolume = settings.MasterVolume;
            config.MusicVolume = settings.MusicVolume;
            config.SFXVolume = settings.SFXVolume;
            config.EngineVolume = settings.EngineVolume;
            config.AmbientVolume = settings.AmbientVolume;
            config.UIVolume = settings.UIVolume;
            config.MuteInBackground = settings.MuteInBackground;

            entityManager.SetComponentData(entity, config);
        }

        /// <summary>
        /// Apply the camera shake settings to ECS CameraSettings, where
        /// CameraSystem reads them.
        /// </summary>
        private void ApplyCameraSettingsToECS()
        {
            cameraSettingsPending = !ecsInitialized || cameraSettingsQuery.IsEmpty;
            if (cameraSettingsPending) return;

            var gameplay = GetSettings().Gameplay;
            cameraSettingsQuery.SetSingleton(new CameraSettings
            {
                ShakeScale = gameplay.CameraShake ? Mathf.Clamp01(gameplay.CameraShakeIntensity) : 0f
            });
        }

        /// <summary>
        /// Save critical settings to PlayerPrefs.
        /// </summary>
        private void SaveSettingsToPrefs()
        {
            var settings = GetSettings();

            PlayerPrefs.SetFloat(PREFS_MASTER_VOLUME, settings.Audio.MasterVolume);
            PlayerPrefs.SetFloat(PREFS_MUSIC_VOLUME, settings.Audio.MusicVolume);
            PlayerPrefs.SetFloat(PREFS_SFX_VOLUME, settings.Audio.SFXVolume);
            PlayerPrefs.SetInt(PREFS_FULLSCREEN, settings.Display.Fullscreen ? 1 : 0);
            PlayerPrefs.SetInt(PREFS_QUALITY, settings.Display.QualityLevel);
            PlayerPrefs.SetInt(PREFS_SPEED_UNIT, (int)settings.Gameplay.SpeedUnit);

            PlayerPrefs.Save();
        }

        /// <summary>
        /// Load settings from PlayerPrefs (fallback).
        /// </summary>
        private void LoadSettingsFromPrefs()
        {
            if (saveData == null) saveData = new NightflowSaveData();

            var audio = saveData.Settings.Audio;
            audio.MasterVolume = PlayerPrefs.GetFloat(PREFS_MASTER_VOLUME, 1f);
            audio.MusicVolume = PlayerPrefs.GetFloat(PREFS_MUSIC_VOLUME, 0.7f);
            audio.SFXVolume = PlayerPrefs.GetFloat(PREFS_SFX_VOLUME, 1f);

            var display = saveData.Settings.Display;
            display.Fullscreen = PlayerPrefs.GetInt(PREFS_FULLSCREEN, 1) == 1;
            display.QualityLevel = PlayerPrefs.GetInt(PREFS_QUALITY, 2);

            var gameplay = saveData.Settings.Gameplay;
            gameplay.SpeedUnit = (SpeedUnit)PlayerPrefs.GetInt(PREFS_SPEED_UNIT, 0);
        }

        #endregion

        #region Leaderboard

        /// <summary>
        /// Get high scores for a specific mode (or all if GameMode not specified).
        /// </summary>
        public List<HighScoreEntry> GetHighScores(GameMode? mode = null)
        {
            if (saveData == null) return new List<HighScoreEntry>();

            var leaderboard = saveData.Leaderboard;

            if (!mode.HasValue)
            {
                return leaderboard.AllScores
                    .OrderByDescending(e => e.Score)
                    .Take(LeaderboardData.MaxEntriesPerMode)
                    .ToList();
            }

            return mode.Value switch
            {
                GameMode.Nightflow => leaderboard.NightflowScores.OrderByDescending(e => e.Score).ToList(),
                GameMode.Redline => leaderboard.RedlineScores.OrderByDescending(e => e.Score).ToList(),
                GameMode.Ghost => leaderboard.GhostScores.OrderByDescending(e => e.Score).ToList(),
                GameMode.Freeflow => leaderboard.FreeflowScores.OrderByDescending(e => e.Score).ToList(),
                _ => new List<HighScoreEntry>()
            };
        }

        /// <summary>
        /// Check if a score qualifies for the leaderboard.
        /// </summary>
        public bool IsHighScore(int score, GameMode mode)
        {
            var scores = GetHighScores(mode);
            if (scores.Count < LeaderboardData.MaxEntriesPerMode)
                return true;

            return score > scores.Last().Score;
        }

        /// <summary>
        /// Get the rank a score would achieve (1-based, 0 = not on board).
        /// </summary>
        public int GetPotentialRank(int score, GameMode mode)
        {
            var scores = GetHighScores(mode);

            for (int i = 0; i < scores.Count; i++)
            {
                if (score > scores[i].Score)
                    return i + 1;
            }

            if (scores.Count < LeaderboardData.MaxEntriesPerMode)
                return scores.Count + 1;

            return 0;
        }

        /// <summary>
        /// Add a new high score entry.
        /// </summary>
        public void AddHighScore(HighScoreEntry entry)
        {
            if (saveData == null) saveData = new NightflowSaveData();

            // Validate entry before adding
            if (entry.Score < 0 || entry.Score > 999_999_999) return;
            if (!float.IsFinite(entry.Distance) || entry.Distance < 0f) return;
            // Reject impossible speeds. There is no in-game top speed (momentum keeps
            // building until the driver loses control), so only implausible values go.
            const float maxRecordableSpeed = GameConstants.MaxPlausibleSpeed;
            if (!float.IsFinite(entry.MaxSpeed) || entry.MaxSpeed < 0f || entry.MaxSpeed > maxRecordableSpeed) return;
            if (!float.IsFinite(entry.TimeSurvived) || entry.TimeSurvived < 0f) return;
            if (entry.Initials == null || entry.Initials.Length == 0)
                entry.Initials = "AAA";
            if (entry.Initials.Length > 3)
                entry.Initials = entry.Initials.Substring(0, 3);
            // Force timestamp to now — prevent spoofing
            entry.Timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            var leaderboard = saveData.Leaderboard;

            // Add to mode-specific list
            var modeList = entry.Mode switch
            {
                GameMode.Nightflow => leaderboard.NightflowScores,
                GameMode.Redline => leaderboard.RedlineScores,
                GameMode.Ghost => leaderboard.GhostScores,
                GameMode.Freeflow => leaderboard.FreeflowScores,
                _ => null
            };

            if (modeList != null)
            {
                modeList.Add(entry);
                modeList.Sort((a, b) => b.Score.CompareTo(a.Score));
                while (modeList.Count > LeaderboardData.MaxEntriesPerMode)
                {
                    modeList.RemoveAt(modeList.Count - 1);
                }
            }

            // Add to all-scores list
            leaderboard.AllScores.Add(entry);
            leaderboard.AllScores.Sort((a, b) => b.Score.CompareTo(a.Score));
            while (leaderboard.AllScores.Count > LeaderboardData.MaxEntriesPerMode * 4)
            {
                leaderboard.AllScores.RemoveAt(leaderboard.AllScores.Count - 1);
            }

            // Update progress
            UpdateProgressFromScore(entry);

            isDirty = true;

            Log.System("SaveManager", $"Added high score {entry.Score} for {entry.Initials}");

            OnNewHighScore?.Invoke(entry);
        }

        /// <summary>
        /// Update lifetime progress from a new score.
        /// </summary>
        private void UpdateProgressFromScore(HighScoreEntry entry)
        {
            var progress = saveData.Progress;

            // Update lifetime stats
            progress.TotalRuns++;
            progress.TotalDistance += entry.Distance;
            progress.TotalTimePlayed += entry.TimeSurvived;
            progress.TotalCrashes++;
            progress.TotalClosePasses += entry.ClosePasses;

            // Update records
            if (entry.Score > progress.HighestScore)
                progress.HighestScore = entry.Score;
            if (entry.MaxSpeed > progress.HighestSpeed)
                progress.HighestSpeed = entry.MaxSpeed;
            if (entry.TimeSurvived > progress.LongestRun)
                progress.LongestRun = entry.TimeSurvived;
            if (entry.Distance > progress.FarthestDistance)
                progress.FarthestDistance = entry.Distance;

            // Update mode-specific stats
            var modeStats = entry.Mode switch
            {
                GameMode.Nightflow => progress.NightflowStats,
                GameMode.Redline => progress.RedlineStats,
                GameMode.Ghost => progress.GhostStats,
                GameMode.Freeflow => progress.FreeflowStats,
                _ => null
            };

            if (modeStats != null)
            {
                modeStats.Runs++;
                if (entry.Score > modeStats.HighScore)
                    modeStats.HighScore = entry.Score;
                if (entry.MaxSpeed > modeStats.BestSpeed)
                    modeStats.BestSpeed = entry.MaxSpeed;
                if (entry.Distance > modeStats.BestDistance)
                    modeStats.BestDistance = entry.Distance;
                if (entry.TimeSurvived > modeStats.BestTime)
                    modeStats.BestTime = entry.TimeSurvived;
            }
        }

        #endregion

        #region Ghost Recordings

        /// <summary>
        /// Get all saved ghost recordings.
        /// </summary>
        public List<GhostRecording> GetGhostRecordings()
        {
            return saveData?.GhostRecordings ?? new List<GhostRecording>();
        }

        /// <summary>
        /// Get a specific ghost recording by ID.
        /// </summary>
        public GhostRecording GetGhostRecording(string id)
        {
            return saveData?.GhostRecordings.FirstOrDefault(g => g.Id == id);
        }

        // Ghost IDs must be GUIDs to prevent path traversal when used as filenames.
        private static bool IsValidGhostId(string id)
        {
            return !string.IsNullOrEmpty(id) && Guid.TryParse(id, out _);
        }

        /// <summary>
        /// Save a ghost recording.
        /// </summary>
        public void SaveGhostRecording(GhostRecording ghost)
        {
            if (ghost == null || !IsValidGhostId(ghost.Id))
            {
                Log.SystemError("SaveManager", "Refused to save ghost with missing or non-GUID Id");
                return;
            }
            if (saveData == null) saveData = new NightflowSaveData();

            // Add to list
            saveData.GhostRecordings.Add(ghost);

            // Limit total ghost recordings (keep best scores)
            const int maxGhosts = 20;
            if (saveData.GhostRecordings.Count > maxGhosts)
            {
                saveData.GhostRecordings.Sort((a, b) => b.Score.CompareTo(a.Score));
                saveData.GhostRecordings.RemoveRange(maxGhosts, saveData.GhostRecordings.Count - maxGhosts);
            }

            // Save ghost to separate file (for large recordings)
            try
            {
                string ghostPath = Path.Combine(GhostDirectory, $"{ghost.Id}.json");
                string json = JsonUtility.ToJson(ghost, false);
                File.WriteAllText(ghostPath, json);

                Log.System("SaveManager", $"Saved ghost {ghost.Id} ({ghost.Inputs.Count} frames)");
            }
            catch (Exception e)
            {
                Log.SystemError("SaveManager", $"Failed to save ghost: {e.Message}");
            }

            isDirty = true;
            OnGhostSaved?.Invoke(ghost);
        }

        /// <summary>
        /// Delete a ghost recording.
        /// </summary>
        public void DeleteGhostRecording(string id)
        {
            if (saveData == null) return;
            if (!IsValidGhostId(id)) return;

            var ghost = saveData.GhostRecordings.FirstOrDefault(g => g.Id == id);
            if (ghost != null)
            {
                saveData.GhostRecordings.Remove(ghost);

                // Delete file
                try
                {
                    string ghostPath = Path.Combine(GhostDirectory, $"{id}.json");
                    if (File.Exists(ghostPath))
                    {
                        File.Delete(ghostPath);
                    }
                }
                catch (Exception e)
                {
                    Log.SystemError("SaveManager", $"Failed to delete ghost file: {e.Message}");
                }

                isDirty = true;
            }
        }

        /// <summary>
        /// Load ghost recordings from disk.
        /// </summary>
        private void LoadGhostRecordings()
        {
            if (saveData == null) return;

            try
            {
                if (Directory.Exists(GhostDirectory))
                {
                    var ghostFiles = Directory.GetFiles(GhostDirectory, "*.json");
                    foreach (var file in ghostFiles)
                    {
                        try
                        {
                            string json = File.ReadAllText(file);
                            var ghost = JsonUtility.FromJson<GhostRecording>(json);

                            if (ghost == null || !IsValidGhostId(ghost.Id))
                            {
                                Log.SystemWarn("SaveManager", $"Skipping ghost file with invalid Id: {file}");
                                continue;
                            }

                            // Ensure it's not already in the list
                            if (!saveData.GhostRecordings.Exists(g => g.Id == ghost.Id))
                            {
                                saveData.GhostRecordings.Add(ghost);
                            }
                        }
                        catch (Exception e)
                        {
                            Log.SystemWarn("SaveManager", $"Failed to load ghost {file}: {e.Message}");
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Log.SystemError("SaveManager", $"Failed to load ghost recordings: {e.Message}");
            }
        }

        /// <summary>
        /// Create a ghost recording from current ECS input buffer.
        /// </summary>
        public GhostRecording CreateGhostFromInputBuffer(
            Entity playerEntity,
            uint seed,
            GameMode mode,
            int score,
            Vector3 startPos,
            Quaternion startRot)
        {
            if (!ecsInitialized) return null;

            var ghost = new GhostRecording
            {
                Seed = seed,
                Mode = mode,
                Score = score,
                StartPosition = startPos,
                StartRotation = startRot,
                Name = $"{mode} - Score {score}"
            };

            // Copy input buffer from ECS
            if (entityManager.HasBuffer<Nightflow.Buffers.InputLogEntry>(playerEntity))
            {
                var buffer = entityManager.GetBuffer<Nightflow.Buffers.InputLogEntry>(playerEntity);

                ghost.Duration = buffer.Length > 0 ? buffer[buffer.Length - 1].Timestamp : 0f;

                for (int i = 0; i < buffer.Length; i++)
                {
                    var entry = buffer[i];
                    ghost.Inputs.Add(new GhostInputFrame(
                        entry.Timestamp,
                        entry.Steer,
                        entry.Throttle,
                        entry.Brake,
                        entry.Handbrake
                    ));
                }
            }

            return ghost;
        }

        #endregion

        #region Progress / Statistics

        /// <summary>
        /// Get current progress data.
        /// </summary>
        public ProgressData GetProgress()
        {
            return saveData?.Progress ?? new ProgressData();
        }

        /// <summary>
        /// Increment a specific statistic.
        /// </summary>
        public void IncrementStat(string statName, float value = 1f)
        {
            if (saveData == null) return;

            var progress = saveData.Progress;

            switch (statName.ToLower())
            {
                case "runs": progress.TotalRuns++; break;
                case "crashes": progress.TotalCrashes++; break;
                case "closepasses": progress.TotalClosePasses += (int)value; break;
                case "distance": progress.TotalDistance += value; break;
                case "time": progress.TotalTimePlayed += value; break;
            }

            isDirty = true;
        }

        #endregion

        #region Challenges

        /// <summary>
        /// Get current challenge data.
        /// </summary>
        public ChallengeData GetChallenges()
        {
            return saveData?.Challenges ?? new ChallengeData();
        }

        /// <summary>
        /// Update challenge data from ECS state.
        /// Called when challenges change or on save.
        /// </summary>
        public void UpdateChallenges(ChallengeData challenges)
        {
            if (saveData == null) saveData = new NightflowSaveData();

            saveData.Challenges = challenges;
            isDirty = true;
        }

        /// <summary>
        /// Update a single challenge's progress.
        /// </summary>
        public void UpdateChallengeProgress(int challengeId, float progress, bool completed)
        {
            if (saveData == null) return;

            var challenges = saveData.Challenges;

            // Check daily challenges
            foreach (var c in challenges.DailyChallenges)
            {
                if (c.ChallengeId == challengeId)
                {
                    c.CurrentProgress = progress;
                    c.Completed = completed;
                    isDirty = true;
                    return;
                }
            }

            // Check weekly challenges
            foreach (var c in challenges.WeeklyChallenges)
            {
                if (c.ChallengeId == challengeId)
                {
                    c.CurrentProgress = progress;
                    c.Completed = completed;
                    isDirty = true;
                    return;
                }
            }
        }

        /// <summary>
        /// Claim reward for a completed challenge.
        /// </summary>
        public int ClaimChallengeReward(int challengeId)
        {
            if (saveData == null) return 0;

            var challenges = saveData.Challenges;

            // Find and claim the challenge
            SavedChallenge found = null;

            foreach (var c in challenges.DailyChallenges)
            {
                if (c.ChallengeId == challengeId && c.Completed && !c.RewardClaimed)
                {
                    found = c;
                    break;
                }
            }

            if (found == null)
            {
                foreach (var c in challenges.WeeklyChallenges)
                {
                    if (c.ChallengeId == challengeId && c.Completed && !c.RewardClaimed)
                    {
                        found = c;
                        break;
                    }
                }
            }

            if (found != null)
            {
                found.RewardClaimed = true;
                challenges.TotalBonusEarned += found.ScoreReward;
                isDirty = true;
                return found.ScoreReward;
            }

            return 0;
        }

        /// <summary>
        /// Sync challenge state from ECS to save data.
        /// </summary>
        public void SyncChallengesFromECS()
        {
            if (!ecsInitialized) return;

            var challengeQuery = entityManager.CreateEntityQuery(
                typeof(Nightflow.Components.DailyChallengeState),
                typeof(Nightflow.Components.ChallengeManagerTag)
            );

            if (challengeQuery.IsEmpty) return;

            var entity = challengeQuery.GetSingletonEntity();
            var state = entityManager.GetComponentData<Nightflow.Components.DailyChallengeState>(entity);
            var buffer = entityManager.GetBuffer<Nightflow.Components.ChallengeBuffer>(entity);

            // Skip sync when challenge systems are disabled (deferred to v0.2.0)
            // Avoid overwriting previously saved challenge data with empty state
            if (buffer.Length == 0 && state.TotalCompleted == 0)
                return;

            var challenges = saveData.Challenges;
            challenges.LastGeneratedDay = state.LastGeneratedDay;
            challenges.TotalCompleted = state.TotalCompleted;
            challenges.CurrentStreak = state.CurrentStreak;
            challenges.BestStreak = state.BestStreak;
            challenges.LastCompletionDay = state.LastCompletionDay;
            challenges.TotalBonusEarned = state.TotalBonusEarned;

            // Clear and rebuild challenge lists
            challenges.DailyChallenges.Clear();
            challenges.WeeklyChallenges.Clear();

            for (int i = 0; i < buffer.Length; i++)
            {
                var c = buffer[i].Value;
                var saved = new SavedChallenge(
                    c.ChallengeId,
                    (int)c.Type,
                    (int)c.Difficulty,
                    c.TargetValue,
                    c.ScoreReward,
                    c.ExpiresAt,
                    c.IsWeekly
                )
                {
                    CurrentProgress = c.CurrentProgress,
                    Completed = c.Completed,
                    RewardClaimed = c.RewardClaimed
                };

                if (c.IsWeekly)
                {
                    challenges.WeeklyChallenges.Add(saved);
                }
                else
                {
                    challenges.DailyChallenges.Add(saved);
                }
            }

            isDirty = true;
        }

        /// <summary>
        /// Load challenge state from save data into ECS.
        /// Call after ECS world is initialized.
        /// </summary>
        public void LoadChallengesIntoECS()
        {
            if (!ecsInitialized) return;

            var challengeQuery = entityManager.CreateEntityQuery(
                typeof(Nightflow.Components.DailyChallengeState),
                typeof(Nightflow.Components.ChallengeManagerTag)
            );

            if (challengeQuery.IsEmpty) return;

            var entity = challengeQuery.GetSingletonEntity();
            var challenges = saveData?.Challenges ?? new ChallengeData();

            // Update state
            var state = new Nightflow.Components.DailyChallengeState
            {
                DaySeed = Nightflow.Components.DailyChallengeState.GetDaySeed(challenges.LastGeneratedDay),
                LastGeneratedDay = challenges.LastGeneratedDay,
                TotalCompleted = challenges.TotalCompleted,
                CurrentStreak = challenges.CurrentStreak,
                BestStreak = challenges.BestStreak,
                LastCompletionDay = challenges.LastCompletionDay,
                TotalBonusEarned = challenges.TotalBonusEarned,
                ActiveChallengeCount = challenges.DailyChallenges.Count + challenges.WeeklyChallenges.Count
            };

            entityManager.SetComponentData(entity, state);

            // Load challenges into buffer
            var buffer = entityManager.GetBuffer<Nightflow.Components.ChallengeBuffer>(entity);
            buffer.Clear();

            foreach (var saved in challenges.DailyChallenges)
            {
                buffer.Add(new Nightflow.Components.ChallengeBuffer
                {
                    Value = SavedToChallenge(saved)
                });
            }

            foreach (var saved in challenges.WeeklyChallenges)
            {
                buffer.Add(new Nightflow.Components.ChallengeBuffer
                {
                    Value = SavedToChallenge(saved)
                });
            }
        }

        private Nightflow.Components.Challenge SavedToChallenge(SavedChallenge saved)
        {
            return new Nightflow.Components.Challenge
            {
                ChallengeId = saved.ChallengeId,
                Type = (Nightflow.Components.ChallengeType)saved.Type,
                Difficulty = (Nightflow.Components.ChallengeDifficulty)saved.Difficulty,
                TargetValue = saved.TargetValue,
                CurrentProgress = saved.CurrentProgress,
                Completed = saved.Completed,
                RewardClaimed = saved.RewardClaimed,
                ScoreReward = saved.ScoreReward,
                ExpiresAt = saved.ExpiresAt,
                IsWeekly = saved.IsWeekly
            };
        }

        #endregion

        #region Public Utilities

        /// <summary>
        /// Force save immediately.
        /// </summary>
        public void ForceSave()
        {
            isDirty = true;
            SaveAll();
        }

        /// <summary>
        /// Mark save data as dirty (will be saved on next auto-save).
        /// </summary>
        public void MarkDirty()
        {
            isDirty = true;
        }

        /// <summary>
        /// Check if there is existing save data.
        /// </summary>
        public bool HasSaveData()
        {
            return File.Exists(MainSavePath);
        }

        /// <summary>
        /// Get the save file path for debugging.
        /// </summary>
        public string GetSavePath()
        {
            return MainSavePath;
        }

        #endregion

        #region Integrity & Validation

        /// <summary>
        /// Compute HMAC-SHA256 of the JSON payload using a device-bound key.
        /// Not meant to be unbreakable — just raises the bar above plain JSON editing.
        /// </summary>
        private static string ComputeHMAC(string json)
        {
            // Derive a per-device key so saves aren't portable between machines
            byte[] key = Encoding.UTF8.GetBytes(
                "NF_" + SystemInfo.deviceUniqueIdentifier + "_SAVE");
            using var hmac = new HMACSHA256(key);
            byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(json));
            return Convert.ToBase64String(hash);
        }

        /// <summary>
        /// Split raw file into JSON + HMAC, verify integrity.
        /// Returns the JSON string if valid, null if tampered or missing HMAC.
        /// Legacy saves without HMAC are accepted once, then re-saved with HMAC.
        /// </summary>
        private string ExtractAndVerify(string raw, string label)
        {
            int sep = raw.IndexOf(HMAC_SEPARATOR, StringComparison.Ordinal);
            if (sep < 0)
            {
                // Legacy save without HMAC — accept but mark dirty so next save adds one
                Log.SystemWarn("SaveManager", $"No HMAC in {label}, accepting legacy save");
                isDirty = true;
                return raw;
            }

            string json = raw.Substring(0, sep);
            string storedHmac = raw.Substring(sep + HMAC_SEPARATOR.Length).Trim();
            string computedHmac = ComputeHMAC(json);

            if (storedHmac != computedHmac)
            {
                Log.SystemError("SaveManager", $"HMAC mismatch in {label} — save data may be tampered");
                return null;
            }

            return json;
        }

        /// <summary>
        /// Clamp all loaded save data fields to valid ranges.
        /// Prevents exploits via save file editing even if HMAC is bypassed.
        /// </summary>
        private void ValidateSaveData()
        {
            if (saveData == null) return;

            // --- Audio (all volumes [0, 1]) ---
            var audio = saveData.Settings.Audio;
            audio.MasterVolume = Mathf.Clamp01(audio.MasterVolume);
            audio.MusicVolume = Mathf.Clamp01(audio.MusicVolume);
            audio.SFXVolume = Mathf.Clamp01(audio.SFXVolume);
            audio.EngineVolume = Mathf.Clamp01(audio.EngineVolume);
            audio.AmbientVolume = Mathf.Clamp01(audio.AmbientVolume);
            audio.UIVolume = Mathf.Clamp01(audio.UIVolume);

            // --- Display ---
            var display = saveData.Settings.Display;
            display.QualityLevel = Mathf.Clamp(display.QualityLevel, 0, 3);
            display.TargetFrameRate = Mathf.Clamp(display.TargetFrameRate, 30, 300);
            display.RefreshRate = Mathf.Clamp(display.RefreshRate, 30, 360);
            display.ResolutionWidth = Mathf.Clamp(display.ResolutionWidth, 640, 7680);
            display.ResolutionHeight = Mathf.Clamp(display.ResolutionHeight, 480, 4320);

            // --- Controls ---
            var controls = saveData.Settings.Controls;
            controls.SteeringSensitivity = Mathf.Clamp(controls.SteeringSensitivity, 0.5f, 2f);
            controls.SteeringDeadzone = Mathf.Clamp01(controls.SteeringDeadzone);
            controls.CameraSensitivity = Mathf.Clamp(controls.CameraSensitivity, 0.5f, 2f);
            controls.VibrationIntensity = Mathf.Clamp01(controls.VibrationIntensity);

            // --- Gameplay ---
            var gameplay = saveData.Settings.Gameplay;
            gameplay.CameraShakeIntensity = Mathf.Clamp01(gameplay.CameraShakeIntensity);
            gameplay.LastPlayedMode = (GameMode)Mathf.Clamp((int)gameplay.LastPlayedMode, 0, (int)GameMode.Freeflow);

            // --- Leaderboard entries ---
            ValidateHighScoreList(saveData.Leaderboard.AllScores);
            ValidateHighScoreList(saveData.Leaderboard.NightflowScores);
            ValidateHighScoreList(saveData.Leaderboard.RedlineScores);
            ValidateHighScoreList(saveData.Leaderboard.GhostScores);
            ValidateHighScoreList(saveData.Leaderboard.FreeflowScores);

            // --- Progress ---
            var progress = saveData.Progress;
            progress.TotalRuns = Mathf.Max(progress.TotalRuns, 0);
            progress.TotalDistance = Mathf.Max(progress.TotalDistance, 0f);
            progress.TotalTimePlayed = Mathf.Max(progress.TotalTimePlayed, 0f);
            progress.TotalCrashes = Mathf.Max(progress.TotalCrashes, 0);
            progress.HighestScore = Mathf.Max(progress.HighestScore, 0);
            progress.HighestSpeed = Mathf.Clamp(progress.HighestSpeed, 0f, 200f);

            // --- Challenges ---
            var challenges = saveData.Challenges;
            challenges.TotalCompleted = Mathf.Max(challenges.TotalCompleted, 0);
            challenges.CurrentStreak = Mathf.Max(challenges.CurrentStreak, 0);
            challenges.BestStreak = Mathf.Max(challenges.BestStreak, 0);
            challenges.TotalBonusEarned = Math.Max(challenges.TotalBonusEarned, 0);
        }

        private static void ValidateHighScoreList(List<HighScoreEntry> scores)
        {
            const int MaxScore = 999_999_999;
            const float MaxPlausibleSpeed = GameConstants.MaxPlausibleSpeed;   // m/s (~1440 km/h)
            const float MaxPlausibleDistance = 500_000f; // meters
            const float MaxPlausibleTime = 36_000f;  // 10 hours

            scores.RemoveAll(e =>
                e.Score < 0 || e.Score > MaxScore ||
                !IsFiniteAndPositive(e.Distance) || e.Distance > MaxPlausibleDistance ||
                !IsFiniteAndPositive(e.MaxSpeed) || e.MaxSpeed > MaxPlausibleSpeed ||
                !IsFiniteAndPositive(e.TimeSurvived) || e.TimeSurvived > MaxPlausibleTime ||
                e.Initials == null || e.Initials.Length > 3);

            // Plausibility: score should not wildly exceed distance × max multiplier
            const float MaxScorePerMeter = 15f; // ~2.5 tier × (1 + 2 risk) × overhead
            scores.RemoveAll(e =>
                e.Distance > 0.1f && e.Score > e.Distance * MaxScorePerMeter);
        }

        private static bool IsFiniteAndPositive(float v)
        {
            return float.IsFinite(v) && v >= 0f;
        }

        #endregion
    }
}
