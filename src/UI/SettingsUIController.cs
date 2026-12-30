// ============================================================================
// Nightflow - Settings UI Controller
// Handles settings panel UI: tabs, bindings, sliders, toggles, and save integration
// ============================================================================

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Nightflow.Save;
using Nightflow.Input;
using Nightflow.Utilities;

namespace Nightflow.UI
{
    /// <summary>
    /// Controls the settings panel UI, syncing with SaveManager and InputBindingManager.
    /// </summary>
    public class SettingsUIController : MonoBehaviour
    {
        [SerializeField] private UIDocument uiDocument;

        // Root elements
        private VisualElement root;
        private VisualElement settingsOverlay;
        private VisualElement settingsPanel;
        private ScrollView settingsContent;

        // Tabs
        private Button tabControls;
        private Button tabAudio;
        private Button tabDisplay;
        private Button tabGameplay;
        private VisualElement controlsContent;
        private VisualElement audioContent;
        private VisualElement displayContent;
        private VisualElement gameplayContent;

        // What the keys work on
        private RowSelection selection;

        // Rebind prompt
        private VisualElement rebindPrompt;
        private Label rebindText;
        private Label rebindTimer;
        private Label rebindHint;

        // Binding buttons (action -> (primary, alternate))
        private Dictionary<InputAction, (Button primary, Button alternate)> bindingButtons;

        // Settings controls
        private Slider sliderSensitivity;
        private Slider sliderDeadzone;
        private Toggle toggleInvertSteering;
        private Toggle toggleVibration;
        private Slider sliderMaster;
        private Slider sliderMusic;
        private Slider sliderSfx;
        private Slider sliderEngine;
        private Slider sliderAmbient;
        private Slider sliderInterface;
        private Toggle toggleMuteBg;
        private Toggle toggleFullscreen;
        private Toggle toggleVsync;
        private DropdownField dropdownQuality;
        private Toggle toggleFps;
        private Toggle toggleSpeedometer;
        private Toggle toggleDamage;
        private DropdownField dropdownHudScale;
        private DropdownField dropdownSpeedUnit;
        private Toggle toggleCameraShake;
        private Slider sliderShakeIntensity;
        private Toggle toggleMotionBlur;
        private Toggle toggleTutorials;

        // Value labels
        private Label valueSensitivity;
        private Label valueDeadzone;
        private Label valueMaster;
        private Label valueMusic;
        private Label valueSfx;
        private Label valueEngine;
        private Label valueAmbient;
        private Label valueInterface;
        private Label valueShakeIntensity;

        // Buttons
        private Button resetControlsButton;
        private Button applyButton;
        private Button backButton;

        // State
        private bool isOpen;
        private bool isLoading;
        private SettingsData pendingSettings;
        private int activeTab;

        private void Awake()
        {
            if (uiDocument == null)
            {
                uiDocument = GetComponent<UIDocument>();
            }
        }

        private void Start()
        {
            if (uiDocument != null && uiDocument.rootVisualElement != null)
            {
                Initialize(uiDocument.rootVisualElement);
            }
            SubscribeToEvents();
        }

        private void OnDestroy()
        {
            UnsubscribeFromEvents();
        }

        /// <summary>Connects the controls. Called once, before anything else.</summary>
        public void Initialize(VisualElement root)
        {
            this.root = root;
            settingsOverlay = root.Q<VisualElement>("settings-overlay");
            settingsPanel = root.Q<VisualElement>("settings-panel");
            settingsContent = root.Q<ScrollView>("settings-content");

            if (settingsOverlay == null)
            {
                Log.SystemWarn("SettingsUIController", "settings-overlay not found");
                return;
            }

            // Tabs
            tabControls = root.Q<Button>("tab-controls");
            tabAudio = root.Q<Button>("tab-audio");
            tabDisplay = root.Q<Button>("tab-display");
            tabGameplay = root.Q<Button>("tab-gameplay");

            controlsContent = root.Q<VisualElement>("controls-tab-content");
            audioContent = root.Q<VisualElement>("audio-tab-content");
            displayContent = root.Q<VisualElement>("display-tab-content");
            gameplayContent = root.Q<VisualElement>("gameplay-tab-content");

            // Rebind prompt
            rebindPrompt = root.Q<VisualElement>("rebind-prompt");
            rebindText = root.Q<Label>("rebind-text");
            rebindTimer = root.Q<Label>("rebind-timer");
            rebindHint = root.Q<Label>("rebind-hint");

            // Initialize binding buttons
            InitializeBindingButtons();

            // Controls sliders/toggles
            sliderSensitivity = root.Q<Slider>("slider-sensitivity");
            sliderDeadzone = root.Q<Slider>("slider-deadzone");
            toggleInvertSteering = root.Q<Toggle>("toggle-invert-steering");
            toggleVibration = root.Q<Toggle>("toggle-vibration");
            valueSensitivity = root.Q<Label>("value-sensitivity");
            valueDeadzone = root.Q<Label>("value-deadzone");

            // Audio sliders
            sliderMaster = root.Q<Slider>("slider-master");
            sliderMusic = root.Q<Slider>("slider-music");
            sliderSfx = root.Q<Slider>("slider-sfx");
            sliderEngine = root.Q<Slider>("slider-engine");
            sliderAmbient = root.Q<Slider>("slider-ambient");
            sliderInterface = root.Q<Slider>("slider-interface");
            toggleMuteBg = root.Q<Toggle>("toggle-mute-bg");
            valueMaster = root.Q<Label>("value-master");
            valueMusic = root.Q<Label>("value-music");
            valueSfx = root.Q<Label>("value-sfx");
            valueEngine = root.Q<Label>("value-engine");
            valueAmbient = root.Q<Label>("value-ambient");
            valueInterface = root.Q<Label>("value-interface");

            // Display toggles/dropdowns
            toggleFullscreen = root.Q<Toggle>("toggle-fullscreen");
            #if UNITY_WEBGL && !UNITY_EDITOR
            // The page has its own full screen button
            if (toggleFullscreen != null) toggleFullscreen.parent.style.display = DisplayStyle.None;
            #endif
            toggleVsync = root.Q<Toggle>("toggle-vsync");
            #if UNITY_WEBGL && !UNITY_EDITOR
            // A browser always waits for the screen
            if (toggleVsync != null) toggleVsync.parent.style.display = DisplayStyle.None;
            #endif
            dropdownQuality = root.Q<DropdownField>("dropdown-quality");
            toggleFps = root.Q<Toggle>("toggle-fps");
            toggleSpeedometer = root.Q<Toggle>("toggle-speedometer");
            toggleDamage = root.Q<Toggle>("toggle-damage");
            dropdownHudScale = root.Q<DropdownField>("dropdown-hud-scale");

            // Gameplay toggles/dropdowns
            dropdownSpeedUnit = root.Q<DropdownField>("dropdown-speed-unit");
            toggleCameraShake = root.Q<Toggle>("toggle-camera-shake");
            sliderShakeIntensity = root.Q<Slider>("slider-shake-intensity");
            toggleMotionBlur = root.Q<Toggle>("toggle-motion-blur");
            toggleTutorials = root.Q<Toggle>("toggle-tutorials");
            valueShakeIntensity = root.Q<Label>("value-shake-intensity");

            // UI Toolkit adds the list of a drop-down to the panel, outside the HUD document and its style sheet
            VisualElement panel = root.panel.visualTree;
            for (int i = 0; i < root.styleSheets.count; i++)
                panel.styleSheets.Add(root.styleSheets[i]);
            // RowSelection does not hear what is chosen there. Wherever the mouse is let go, that is the marked entry
            panel.RegisterCallback<PointerUpEvent>(_ =>
            {
                if (MarkedEntry != null)
                    RowSelection.PlaySound();
            }, TrickleDown.TrickleDown);
            panel.RegisterCallback<NavigationSubmitEvent>(_ =>
            {
                if (IsListOpen)
                    RowSelection.PlaySound();
            }, TrickleDown.TrickleDown);
            panel.RegisterCallback<NavigationMoveEvent>(StartBesideTheChoice, TrickleDown.TrickleDown);

            // Buttons
            resetControlsButton = root.Q<Button>("reset-controls");
            applyButton = root.Q<Button>("settings-apply");
            backButton = root.Q<Button>("settings-back");

            // Setup callbacks
            SetupCallbacks();
            selection = new RowSelection(settingsOverlay, root.Q("settings-tabs"), settingsContent, root.Q("settings-buttons"));
        }

        private void InitializeBindingButtons()
        {
            bindingButtons = new Dictionary<InputAction, (Button, Button)>();

            // Map actions to button names
            var actionButtonMap = new Dictionary<InputAction, (string primary, string alt)>
            {
                { InputAction.Accelerate, ("bind-accelerate-primary", "bind-accelerate-alt") },
                { InputAction.Brake, ("bind-brake-primary", "bind-brake-alt") },
                { InputAction.SteerLeft, ("bind-steer-left-primary", "bind-steer-left-alt") },
                { InputAction.SteerRight, ("bind-steer-right-primary", "bind-steer-right-alt") },
                { InputAction.Handbrake, ("bind-handbrake-primary", "bind-handbrake-alt") },
                { InputAction.Pause, ("bind-pause-primary", "bind-pause-alt") },
                { InputAction.LookBack, ("bind-look-back-primary", "bind-look-back-alt") },
            };

            foreach (var kvp in actionButtonMap)
            {
                var primary = root.Q<Button>(kvp.Value.primary);
                var alt = root.Q<Button>(kvp.Value.alt);

                if (primary != null && alt != null)
                {
                    bindingButtons[kvp.Key] = (primary, alt);

                    // Setup click handlers
                    var action = kvp.Key;
                    primary.clicked += () => StartRebind(action, true);
                    alt.clicked += () => StartRebind(action, false);
                }
            }
        }

        private void SetupCallbacks()
        {
            // Tab buttons
            if (tabControls != null) tabControls.clicked += () => SwitchTab(0);
            if (tabAudio != null) tabAudio.clicked += () => SwitchTab(1);
            if (tabDisplay != null) tabDisplay.clicked += () => SwitchTab(2);
            if (tabGameplay != null) tabGameplay.clicked += () => SwitchTab(3);

            // Sliders with value display
            SetupSlider(sliderSensitivity, valueSensitivity, v => $"{v:F1}");
            SetupSlider(sliderDeadzone, valueDeadzone, v => $"{v:F2}");
            SetupSlider(sliderMaster, valueMaster, v => $"{Mathf.RoundToInt(v * 100)}%");
            SetupSlider(sliderMusic, valueMusic, v => $"{Mathf.RoundToInt(v * 100)}%");
            SetupSlider(sliderSfx, valueSfx, v => $"{Mathf.RoundToInt(v * 100)}%");
            SetupSlider(sliderEngine, valueEngine, v => $"{Mathf.RoundToInt(v * 100)}%");
            SetupSlider(sliderAmbient, valueAmbient, v => $"{Mathf.RoundToInt(v * 100)}%");
            SetupSlider(sliderInterface, valueInterface, v => $"{Mathf.RoundToInt(v * 100)}%");
            SetupSlider(sliderShakeIntensity, valueShakeIntensity, v => $"{Mathf.RoundToInt(v * 100)}%");
            foreach (var slider in new[] { sliderMaster, sliderMusic, sliderSfx, sliderEngine, sliderAmbient, sliderInterface })
                PreviewVolume(slider);

            // Buttons
            if (resetControlsButton != null) resetControlsButton.clicked += OnResetControls;
            if (applyButton != null) applyButton.clicked += OnApply;
            if (backButton != null) backButton.clicked += OnBack;
        }

        private void SetupSlider(Slider slider, Label valueLabel, Func<float, string> formatter)
        {
            if (slider == null) return;

            slider.RegisterValueChangedCallback(evt =>
            {
                if (valueLabel != null)
                {
                    valueLabel.text = formatter(evt.newValue);
                }
            });
        }

        private void SubscribeToEvents()
        {
            var bindingManager = InputBindingManager.Instance;
            if (bindingManager != null)
            {
                bindingManager.OnKeyRebound += OnKeyRebound;
                bindingManager.OnRebindCancelled += OnRebindCancelled;
                bindingManager.OnRebindStarted += OnRebindStarted;
            }
        }

        private void UnsubscribeFromEvents()
        {
            var bindingManager = InputBindingManager.Instance;
            if (bindingManager != null)
            {
                bindingManager.OnKeyRebound -= OnKeyRebound;
                bindingManager.OnRebindCancelled -= OnRebindCancelled;
                bindingManager.OnRebindStarted -= OnRebindStarted;
            }
        }

        private void Update()
        {
            if (!isOpen) return;

            // Update rebind timer display
            var bindingManager = InputBindingManager.Instance;
            if (bindingManager != null && bindingManager.IsRebinding)
            {
                if (rebindTimer != null)
                {
                    rebindTimer.text = Mathf.CeilToInt(bindingManager.RebindTimeRemaining).ToString();
                }
            }
        }

        #region Open/Close

        // MenuController shows and hides the window, together with the menu it was opened from

        public void Open()
        {
            if (settingsOverlay == null) return;

            isOpen = true;

            // Load current settings
            LoadSettings();

            // Update binding displays
            RefreshBindingDisplay();

            // Select first tab
            SwitchTab(0);
            selection.SelectTabs();
        }

        public void Close()
        {
            if (settingsOverlay == null) return;

            isOpen = false;

            // Cancel any active rebind
            var bindingManager = InputBindingManager.Instance;
            if (bindingManager != null && bindingManager.IsRebinding)
            {
                bindingManager.CancelRebinding();
            }

            HideRebindPrompt();

            // Volumes that were tried out but not applied go back
            SaveManager.Instance?.PreviewAudioSettings(null);
        }

        public bool IsOpen => isOpen;

        #endregion

        #region Keys

        /// <summary>
        /// Whether a click has opened the list of a drop-down. UI Toolkit works it with
        /// the same keys, so meanwhile they are not for the settings.
        /// </summary>
        public bool IsListOpen => root.panel.visualTree.Q(className: GenericDropdownMenu.ussClassName) != null;

        public void UseKeys(in MenuKeys keys) => selection.Use(keys);

        /// <summary>The entry of an open list that a click or Enter would choose.</summary>
        private VisualElement MarkedEntry => root.panel.visualTree.Query(className: GenericDropdownMenu.itemUssClassName).Hovered().First();

        /// <summary>
        /// Nothing is marked in a list that has just opened, and Unity's first step leads to its
        /// top or its bottom, wherever the current choice is. These steps follow that one, as far
        /// as the entry beside the choice. At the end of the list they stop on the choice itself.
        /// </summary>
        private void StartBesideTheChoice(NavigationMoveEvent first)
        {
            // While no list is open, and still in the frame in which one opens, the keys are for the panel itself.
            // They come all the time while driving, and to look for an entry means to go through the whole HUD
            VisualElement panel = root.panel.visualTree;
            if (first.target == panel)
                return;

            // These steps come by here, too, and must not lead to more. Unlike those of the keys and the stick, they have no move
            if (first.move == Vector2.zero || MarkedEntry != null)
                return;

            VisualElement choice = panel.Query(className: GenericDropdownMenu.itemUssClassName).Checked().First();
            if (choice == null)
                return;

            VisualElement list = choice.hierarchy.parent;
            int place = list.IndexOf(choice);
            int steps = first.direction switch
            {
                NavigationMoveEvent.Direction.Down => place + 1,
                NavigationMoveEvent.Direction.Up => list.childCount - place,
                _ => 0
            };
            for (int i = 0; i < steps; i++)
            {
                using (NavigationMoveEvent step = NavigationMoveEvent.GetPooled(first.direction))
                {
                    step.target = list;
                    panel.SendEvent(step);  // handed out after the first one
                }
            }
        }

        #endregion

        #region Tab Management

        private void SwitchTab(int tabIndex)
        {
            activeTab = tabIndex;

            // Update tab button states
            UpdateTabButton(tabControls, tabIndex == 0);
            UpdateTabButton(tabAudio, tabIndex == 1);
            UpdateTabButton(tabDisplay, tabIndex == 2);
            UpdateTabButton(tabGameplay, tabIndex == 3);

            // Show/hide content
            SetTabContentVisible(controlsContent, tabIndex == 0);
            SetTabContentVisible(audioContent, tabIndex == 1);
            SetTabContentVisible(displayContent, tabIndex == 2);
            SetTabContentVisible(gameplayContent, tabIndex == 3);

            // Every tab starts at its top
            if (settingsContent != null) settingsContent.scrollOffset = Vector2.zero;
        }

        private void UpdateTabButton(Button button, bool open)
        {
            button?.EnableInClassList("active", open);
        }

        private void SetTabContentVisible(VisualElement content, bool visible)
        {
            if (content == null) return;

            if (visible)
            {
                content.RemoveFromClassList("hidden");
            }
            else
            {
                content.AddToClassList("hidden");
            }
        }

        #endregion

        #region Settings Load/Save

        private void LoadSettings()
        {
            var saveManager = SaveManager.Instance;
            if (saveManager == null) return;

            var settings = saveManager.GetSettings();
            pendingSettings = settings;
            isLoading = true;

            // Controls
            SetSliderValue(sliderSensitivity, settings.Controls.SteeringSensitivity);
            SetSliderValue(sliderDeadzone, settings.Controls.SteeringDeadzone);
            SetToggleValue(toggleInvertSteering, settings.Controls.InvertSteering);
            SetToggleValue(toggleVibration, settings.Controls.VibrationEnabled);

            // Audio
            SetSliderValue(sliderMaster, settings.Audio.MasterVolume);
            SetSliderValue(sliderMusic, settings.Audio.MusicVolume);
            SetSliderValue(sliderSfx, settings.Audio.SFXVolume);
            SetSliderValue(sliderEngine, settings.Audio.EngineVolume);
            SetSliderValue(sliderAmbient, settings.Audio.AmbientVolume);
            SetSliderValue(sliderInterface, settings.Audio.UIVolume);
            SetToggleValue(toggleMuteBg, settings.Audio.MuteInBackground);

            // Display
            SetToggleValue(toggleFullscreen, settings.Display.Fullscreen);
            SetToggleValue(toggleVsync, settings.Display.VSync);
            SetDropdownValue(dropdownQuality, settings.Display.QualityLevel);
            SetToggleValue(toggleFps, settings.Display.ShowFPS);
            SetToggleValue(toggleSpeedometer, settings.Display.ShowSpeedometer);
            SetToggleValue(toggleDamage, settings.Display.ShowDamageIndicator);
            SetDropdownValue(dropdownHudScale, (int)settings.Display.HUDScale);

            // Gameplay
            SetDropdownValue(dropdownSpeedUnit, (int)settings.Gameplay.SpeedUnit);
            SetToggleValue(toggleCameraShake, settings.Gameplay.CameraShake);
            SetSliderValue(sliderShakeIntensity, settings.Gameplay.CameraShakeIntensity);
            SetToggleValue(toggleMotionBlur, settings.Gameplay.MotionBlur);
            SetToggleValue(toggleTutorials, settings.Gameplay.Tutorials);
            isLoading = false;
        }

        private void ApplySettings()
        {
            var saveManager = SaveManager.Instance;
            if (saveManager == null) return;

            var settings = saveManager.GetSettings();

            // Controls
            settings.Controls.SteeringSensitivity = GetSliderValue(sliderSensitivity, 1f);
            settings.Controls.SteeringDeadzone = GetSliderValue(sliderDeadzone, 0.1f);
            settings.Controls.InvertSteering = GetToggleValue(toggleInvertSteering);
            settings.Controls.VibrationEnabled = GetToggleValue(toggleVibration);

            // Audio
            settings.Audio = ReadAudioSettings();

            // Display
            settings.Display.Fullscreen = GetToggleValue(toggleFullscreen);
            settings.Display.VSync = GetToggleValue(toggleVsync);
            settings.Display.QualityLevel = GetDropdownValue(dropdownQuality, 2);
            settings.Display.ShowFPS = GetToggleValue(toggleFps);
            settings.Display.ShowSpeedometer = GetToggleValue(toggleSpeedometer);
            settings.Display.ShowDamageIndicator = GetToggleValue(toggleDamage);
            settings.Display.HUDScale = (HUDScale)GetDropdownValue(dropdownHudScale, 1);

            // Gameplay
            settings.Gameplay.SpeedUnit = (SpeedUnit)GetDropdownValue(dropdownSpeedUnit, 0);
            settings.Gameplay.CameraShake = GetToggleValue(toggleCameraShake);
            settings.Gameplay.CameraShakeIntensity = GetSliderValue(sliderShakeIntensity, 1f);
            settings.Gameplay.MotionBlur = GetToggleValue(toggleMotionBlur);
            settings.Gameplay.SetTutorials(GetToggleValue(toggleTutorials));

            // Apply and save
            saveManager.UpdateSettings(settings);
        }

        private Save.AudioSettings ReadAudioSettings()
        {
            return new Save.AudioSettings
            {
                MasterVolume = GetSliderValue(sliderMaster, 1f),
                MusicVolume = GetSliderValue(sliderMusic, 0.7f),
                SFXVolume = GetSliderValue(sliderSfx, 1f),
                EngineVolume = GetSliderValue(sliderEngine, 0.8f),
                AmbientVolume = GetSliderValue(sliderAmbient, 0.5f),
                UIVolume = GetSliderValue(sliderInterface, 0.8f),
                MuteInBackground = GetToggleValue(toggleMuteBg)
            };
        }

        /// <summary>Volume sliders are heard while they move, before they are saved.</summary>
        private void PreviewVolume(Slider slider)
        {
            slider?.RegisterValueChangedCallback(_ =>
            {
                if (isOpen && !isLoading) SaveManager.Instance?.PreviewAudioSettings(ReadAudioSettings());
            });
        }

        #endregion

        #region Rebinding

        private void StartRebind(InputAction action, bool primary)
        {
            var bindingManager = InputBindingManager.Instance;
            if (bindingManager == null) return;

            if (bindingManager.StartRebinding(action, primary))
            {
                ShowRebindPrompt(action);
            }
        }

        private void ShowRebindPrompt(InputAction action)
        {
            if (rebindPrompt == null) return;

            rebindPrompt.RemoveFromClassList("hidden");

            if (rebindText != null)
            {
                string actionName = InputBindingManager.GetActionDisplayName(action);
                rebindText.text = $"Press a key for {actionName}...";
            }

            var bindingManager = InputBindingManager.Instance;
            if (rebindHint != null && bindingManager != null)
            {
                rebindHint.text = $"{bindingManager.GetControlName(InputAction.Cancel)} to cancel";
            }
        }

        private void HideRebindPrompt()
        {
            if (rebindPrompt == null) return;
            rebindPrompt.AddToClassList("hidden");
        }

        private void OnRebindStarted(InputAction action)
        {
            // Highlight the button being rebound
            if (bindingButtons.TryGetValue(action, out var buttons))
            {
                buttons.primary?.AddToClassList("listening");
                buttons.alternate?.AddToClassList("listening");
            }
        }

        private void OnKeyRebound(InputAction action, KeyCode key)
        {
            RowSelection.PlaySound();
            HideRebindPrompt();
            RefreshBindingDisplay();

            // Remove listening class
            if (bindingButtons.TryGetValue(action, out var buttons))
            {
                buttons.primary?.RemoveFromClassList("listening");
                buttons.alternate?.RemoveFromClassList("listening");
            }
        }

        private void OnRebindCancelled()
        {
            HideRebindPrompt();

            // Remove listening class from all buttons
            foreach (var buttons in bindingButtons.Values)
            {
                buttons.primary?.RemoveFromClassList("listening");
                buttons.alternate?.RemoveFromClassList("listening");
            }
        }

        private void RefreshBindingDisplay()
        {
            var bindingManager = InputBindingManager.Instance;
            if (bindingManager == null) return;

            foreach (var kvp in bindingButtons)
            {
                var action = kvp.Key;
                var (primary, alternate) = kvp.Value;

                string primaryText = bindingManager.GetBindingDisplayName(action, true);
                string altText = bindingManager.GetBindingDisplayName(action, false);

                if (primary != null) primary.text = primaryText;
                if (alternate != null) alternate.text = altText;
            }
        }

        #endregion

        #region Button Handlers

        private void OnResetControls()
        {
            var bindingManager = InputBindingManager.Instance;
            if (bindingManager != null)
            {
                bindingManager.ResetToDefaults();
                RefreshBindingDisplay();
            }

            // Reset control settings to defaults
            SetSliderValue(sliderSensitivity, 1f);
            SetSliderValue(sliderDeadzone, 0.1f);
            SetToggleValue(toggleInvertSteering, false);
            SetToggleValue(toggleVibration, true);
        }

        private void OnApply()
        {
            ApplySettings();
            Close();
        }

        private void OnBack()
        {
            Close();
        }

        #endregion

        #region UI Helpers

        private void SetSliderValue(Slider slider, float value)
        {
            if (slider != null) slider.value = value;
        }

        private float GetSliderValue(Slider slider, float defaultValue)
        {
            return slider != null ? slider.value : defaultValue;
        }

        private void SetToggleValue(Toggle toggle, bool value)
        {
            if (toggle != null) toggle.value = value;
        }

        private bool GetToggleValue(Toggle toggle)
        {
            return toggle != null && toggle.value;
        }

        private void SetDropdownValue(DropdownField dropdown, int index)
        {
            if (dropdown != null && index >= 0 && index < dropdown.choices.Count)
            {
                dropdown.index = index;
            }
        }

        private int GetDropdownValue(DropdownField dropdown, int defaultValue)
        {
            return dropdown != null ? dropdown.index : defaultValue;
        }

        #endregion
    }
}
