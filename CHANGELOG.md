# Changelog

All notable changes to Nightflow will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

---

## [Unreleased]

### Added

#### Touch Controls
- The browser version can be played on phones and tablets, with fingers alone: start, drive, pause, retry and every menu. Before, it needed keys or a controller
- Two arrows side by side steer, for the left thumb: a tap is one lane, holding goes on. **E-BRAKE**, **BRAKE** and **GAS** are side by side for the right one. E-BRAKE is the handbrake. While the car is too fast for it, it is dim and only brakes. The pause button is in the top right corner
- Nobody has to hit a button exactly. In the lower part of the screen the left half steers and the right half has the pedals, and only the place from side to side counts, not the height: a thumb can rock from arrow to arrow, or slide from the gas to the brake, without being lifted. One that trembles or creeps while it holds on changes nothing (`TouchControls`, `TouchControlsTests`)
- The display and all menus are arranged for small screens, sideways and upright (`PhoneLayout`, `NightflowTouch.uss`). Letters are at least 11 pixels high, buttons at least 44, and nothing lies over the car. `MenuTests.Phones.cs` checks that in 18 window sizes from 320x480 to 1366x1024, and in four smaller ones, such as half a screen beside another app, with smaller letters
- Hints, settings and start page name the buttons on the screen. Whoever goes on with a key or a controller gets those named, and the buttons are gone
- A call, another app, the address bar of the browser or turning the phone pauses the run
- On a phone held upright the camera shows the lanes beside the car, too. Before, the car filled half of the screen
- Where the browser allows it, the game starts in full screen on phones, and goes back to it after a visit to another app. An iPhone does not

#### Start Screen
- The web page opens on a picture of the game instead of an empty road. The title stands on a red pulse line, like on a heart monitor, that spikes between its words. Below it the player's car drives towards the city's skyline, and an ambulance with flashing lights overtakes
- While the game loads, a bar fills in the place of the button, the road lights up towards the horizon, and the heart beats faster. **Start driving** moves into the picture while it fades to the game
- It adapts to the window: an upright one has the title in two lines with the spike beside them, a phone on its side has text and button next to the cars. Nothing moves if the system asks for less motion
- The page paints it itself, without image files or libraries (`build/webgl/WebGLTemplates/Nightflow/index.html`): once, as soon as it has asked for the game's files. After that all motion is up to the browser's compositor, so the picture stays smooth while the game loads
- The title in the game's own menu stands on the same pulse line, with a light that runs along it (`PulseLine`, `PulseLineTests`)

#### Winding Road
- The road has twists and turns, ups and downs. A run starts on a calm road; bends and hills build up slowly over about two and a half minutes, with straight stretches between them. Before, the road was almost straight and flat from beginning to end
- **RoadPlan** - How the road winds, as pure logic (`RoadPlanTests`): bends from 350 m radius down to 150 m, slopes from 5% up to 11%, straight stretches from 4-7 s down to 3-5.5 s. Every bend, crest and dip is built for the speed the car will have when it gets there: holding the lane takes about half the grip, up to three quarters for a player who suddenly stays on the gas, and a hazard behind a crest or a bend comes into view in time
- After a hit that ruins the tires, the bends that follow are built for the grip that is left. At high speed they get wider
- The road leans into its bends, which takes load off the tires and lets the player see further into them
- Every run gets a new road, calm again at its start. It is built while the screen is black after the last run
- Tunnels, overpasses and forks stand on straight, level stretches, with open road before and after them. About every 25 seconds there is one, at any speed; before, they came by distance, so a fast car met many more than a slow one
- Cars, emergency vehicles, hazards, wrecks and the ghost follow the road through bends and over hills, on its surface and in their lanes. `RoadSystemsTests` drives the game's own systems over the road they build
- What the haze hides altogether is no longer drawn. So the road, whose pieces are shorter now, takes fewer drawing steps than before: about 40 instead of 70 in a picture, with its lamps

#### Detailed Cars
- Cars show what they are made of: outlined windows, doors with handles, hood and trunk lid, fenders, bumpers, lamps, license plate, mirrors, and wheels with tires and rims. Before, they were boxes covered in triangles
- They have an interior, with seats, headrests, a dashboard and a steering wheel. It only shows through the windows
- Six models instead of one shape in three sizes: sedan, SUV with a spare wheel and luggage, truck with its cargo, police car with white doors and a cage behind the front seats, ambulance with a stretcher, and fire engine with ladders and hoses (`SedanModel`, `SuvModel`, `TruckModel`, `PoliceModel`, `AmbulanceModel`, `FireEngineModel`). Built in code from shared parts (`WireModel`, `CarParts`), covered by `VehicleModelTests` and `WireModelTests`
- Emergency vehicles look like their siren sounds. Before, ambulances and fire engines came along as police cars
- A crashed car in the road looks like one, with a crumpled nose, a hood that popped up, an open door, a missing wheel and hanging bumpers, instead of a tilted box (`WreckModel`)

#### Browser Version (WebGL 2)
- `build/build-webgl.sh` and `build/build-webgl.ps1` build the game for the browser from `src/` alone: they generate a Unity 2022.3 project, and `NightflowWebGLBuild` creates the scene, configs, URP asset and player settings. The build stops if the scene is incomplete instead of producing a black page. See [build/README.md](build/README.md)
- Web page template with a loading screen, a start button (browsers allow sound and keyboard capture only after a click) and full screen
- `WireframeMeshBuilder` - Bakes the glowing lines into the mesh, because WebGL 2 has no geometry shaders. The wireframe shaders look the same on every platform. Covered by `WireframeMeshBuilderTests`
- `GamepadButtons` - Reads gamepads straight from the browser (`NightflowGamepad.jslib`), with analog triggers and the D-pad, and by XInput's numbering elsewhere. Covered by `GamepadButtonsTests`

#### Sound and Music
- The game has sound. Everything is synthesized in code when it starts (`src/Audio/Synth/`), so there are no recordings to add or license; an `AudioClipCollection` can still replace any of it. See [specs/07-audio.md](specs/07-audio.md)
- **EngineSound** - An engine with six gears that shifts by load, runs flat when damaged and dies in a crash
- Impacts by closing speed (three takes each) with breaking glass, scraping while cars stay in touch, and cars passing by
- Police, ambulance and fire sirens with doppler. Emergency vehicles are now all three kinds
- Tires that squeal before the grip limit, wind, road and tunnel ambience
- Music for the menu, the road (three layers that follow speed, multiplier and damage) and the crash summary, all in time with each other
- Menu, score, multiplier, near miss, damage warning, game over and high score sounds
- Browser: tunnel echo, a limiter, and silence in a hidden tab (`NightflowAudio.jslib`)
- Settings: an INTERFACE volume, and volume changes can be heard while the slider moves
- `AudioTests`

#### Settings That Work
Several entries on the settings screen were saved but changed nothing. Now they do:
- **CAMERA SHAKE** and **SHAKE INTENSITY** scale every shake of the camera; hits and crashes now shake it, by how hard they are (`ImpactShake`)
- **MOTION BLUR** - A blur of its own that works without depth, also in browsers: the road streaks past and the car stays sharp (`MotionBlurPass`)
- **QUALITY** - Low to Ultra change resolution, line smoothing and effects (`GraphicsQuality`). High looks as before
- **VIBRATION** - Gamepads vibrate on hits, in crashes, in drifts and near the grip limit, in browsers and on Windows (`GamepadRumble`)
- **STEERING SENSITIVITY** above 1.0 makes a difference on a keyboard: lane changes are quicker
- Gamepad triggers work in browsers, where Unity does not report them
- **SHOW TUTORIALS** - Driving hints for new players, one at a time, with their own key bindings. Each goes away once the player has done what it says (`TutorialGuide`)
- V-SYNC is not shown in browsers, which always wait for the screen
- `SettingsTests`

#### Emergency Vehicles in Traffic
- Emergency vehicles no longer drive through other cars, wrecks, barriers and each other. They find their way through traffic by the look ahead that also keeps the road open for the player, and brake behind what they cannot get around (`WayThrough.SideToTake`, `VehicleContact.ChaseSpeed`)
- They speed up and brake like vehicles instead of changing speed from one frame to the next
- They still catch up with a fast player, traffic or not: they drive a quarter faster than the player at high speed, and faster again far behind (`EmergencyVehicleSystem.CruiseSpeed`, `EmergencyVehicleTests`). Out of sight, 25 m behind the player, the road is cleared for them
- One that has been held up ahead of the player does not pull out right in front of them, and leaves the road if the player overtakes it again
- Running into the back of one is like running into any other car, but does not push it ahead
- Traffic makes room for every emergency vehicle: a car in the way changes lanes, or hurries on until it can. Before, it slowed down right in front of the siren
- No car pulls out, or appears, right in front of an emergency vehicle
- Steering towards an emergency vehicle alongside takes the car as close to it as it can go, as it does next to any other car. The autopilot no longer cuts in on one
- The EMERGENCY VEHICLE warning and the car's easing aside go by when the emergency vehicle will really arrive, not by the speed it would like to go. The warning does not flicker when the vehicle is held up on the way
- Letting an emergency vehicle past pays its risk bonus once for each one, and not for one that dropped back or hit the player

#### Traffic Collisions
- **VehicleCollisionSystem** - Traffic and emergency vehicles are solid. Hitting traffic dents the car by closing speed and wrecks it above 25 m/s (`CrashReason.VehicleCollision`, "TRAFFIC COLLISION" on the summary screen). Emergency vehicles shove the player into the next lane and wipe the risk multiplier; their rams only wreck a player who is braking, slower than 20 m/s or more than 60% damaged (spec 04)
- **VehicleContact** - The rules as pure logic: which side two cars met on, how hard, when it wrecks, and the speed for following a car (`VehicleContactTests`)
- **WayThrough** - Keeps moving cars from closing all four lanes in front of the player: the one in the way hurries on or changes lanes (`WayThroughTests`)
- Traffic keeps its distance to the car ahead and only changes into a lane with room; the autopilot does the same (`AutopilotLogic.TrafficThreat`)
- Traffic moves over for hazards in its lane and for a siren behind it, where a lane is free. Where none is, it stops in front of a wreck or barrier and pulls out when there is room, instead of driving through it
- Yielding to a siren moves the car 0.7 m at most: it happens without steering and used to push the player into cars and hazards in the next lane
- An emergency vehicle only shoves the player into a lane with room and time to react, at the pace of a normal lane change, and gets out of the way of a player who has just changed into its lane
- After ramming the player once, an emergency vehicle waits behind the bumper; it drives on when the two only touch doors
- Cars that stay in touch count as one hit, taps wear no components, and cars pushed sideways stop at the barrier
- A run paused in traffic gets its speed back on resuming (`Autopilot.ResumeSpeed`), now that the autopilot has to queue behind slower cars; it leaves time for a car or hazard ahead, and the brake holds it off

#### Momentum Without Terminal Velocity
- **VehicleDynamics** - One pure, unit-tested home for how the car builds speed and how it loses control (`VehicleDynamicsTests`, including the hardest bends the road plan builds). There is no top speed in any mode: while the player drives, the run carries the car at a pace that keeps climbing (`25 + 0.25·t²/(t + 30) + 0.0012·d` m/s: ~195 km/h at 2 min, ~340 km/h at 4 min, ~505 km/h at 6 min). Throttle boosts above it (shrinking with speed, never zero), the brake trims it but never below 70% of the pace (held, it trails that floor as it rises), and nothing slows the car on its own
- **Grip and loss of control** - Grip falls with speed (the car goes light: halved at 140 m/s) while corners (`v²·curvature / 3`: the road leans into its bends and takes the rest) and lane changes load the tyres more. Past the limit the car runs wide and the rear steps out; catch it (brake, counter-steer, stop asking) or slide past the survivable slip angle for the speed and the run ends with the new `LOST CONTROL` crash. Slow spins stay survivable; the handbrake gets riskier as the momentum builds. The road is built so that every bend can be held; only right after a hit that ruined the tyres a player may have to lift off. Lane changes slide from ~78 m/s in the sharpest bends and from ~108 m/s on a straight, and spin out from ~125 and ~140 m/s
- **TractionState** - Tyre load vs grip written by LaneMagnetismSystem and read by movement, crash, camera, audio, post-processing and the HUD
- **Readable edge** - `TRACTION LIMIT` / `LOSING GRIP` HUD warning (with hysteresis), tyre squeal from tyre load, camera shake and chromatic fringe as usage nears 1; a slide caught without crashing pays a "slide save" risk bonus
- **Speed keeps building on screen** - FOV, camera pull-back, motion blur, chromatic aberration, speed lines, wind and engine pitch follow one curve (`VehicleDynamics.SpeedFeel`) that keeps rising instead of maxing out at 250 km/h; the engine climbs through a five-ratio gearbox plus an endless top gear; the HUD speed dots span 100-340 km/h
- **Crash slow motion** - `TimeScaleDriver` (self-instantiating) finally applies the crash flow's time-scale hint: 0.3x on impact easing back to 1x before the fade, never below 0.25x
- **Collision speed penalty** - Hits cost 30% of the impact speed (spec 10), which the pace then rebuilds
- `GameFlowLogic.TakeoverIntent/LosingControl/TogglePause/UpdateHeldPause`, `AutopilotLogic.EaseTargetSpeed/DetectionRange/SpeedControl/LaneChangeDuration`, `VehicleDynamics.StepAvoidance/LaneChangeTakesYield/YieldDuringLaneChange/ForkMagnetismScale/LeanAt`, `AutopilotLogic.LaneEscape`, `SplineUtilities.EvaluateSignedCurvature`, `GameConstants.MaxPlausibleSpeed`, `CrashReason.LostControl`, `GameState.TakeoverArmed/DismissArmed/RunSuspended/PlayerLosingControl/PauseRequested/PauseResumeGuard`, `UIState.PausePending`, `SteeringState.LaneChangeAborting`, `UIState.TractionUsage/TractionWarning`

#### In-Run Difficulty Curve
- **DifficultyCurve** - One smooth, unit-tested ramp per run drives traffic density and speed, hazard rate and lethality, and emergency frequency. It eases in, hits the spec's full difficulty at 10 km / 5 min, and keeps building on an asymptotic overdrive tail with no steps, kinks or plateaus. Covered by `DifficultyCurveTests`. (Its capped base cruise speed was superseded by the uncapped pace, see Momentum Without Terminal Velocity)
- **HazardPlacement** - Fairness rule for hazard lanes: within a lane change's worth of road (~90 m at top speed) two lanes always stay free and no blocked lane is cut off from a free neighbour. Covered by `HazardPlacementTests`
- **AdaptiveDifficultyLogic** - Pure cross-run skill rules (run counting, profile update, target, smoothing). Covered by `AdaptiveDifficultyLogicTests`
- `Hazard.Lane` (lane stored at spawn) and `ScoreSummary.HazardsHit`

### Fixed

#### High Speed
- Glowing white balls flew at the camera and covered the road. The speed lines' shader took the root of a negative number in pixels at the end of a line, and the glow spread each of these over up to half the screen. With edge smoothing (QUALITY Medium and up) it began with the first lines, at about 125 km/h, and at 300 km/h it was there all the time; on Low it flashed up for single frames. `ShaderTests` looks for such pixels
- Should another shader ever draw a pixel that is not a number, it stays a dot: the motion blur does not smear it, and the glow has a limit
- Speed lines came at the camera from all around it, also in front of the road. Now they hang beside the road, outside the barriers and high above the traffic, while the car passes them, and go out before they come close. They are blue, violet and cyan instead of white (`SpeedLinesTests`)
- For two seconds after a tunnel, stars and skyline were smeared as if they were its ceiling. The motion blur went by the light, which changes slowly there; now it goes by where the camera is

#### Loading the Web Page
- **Enter** on the button of the start page did nothing visible: the game behind the page took the key and, after a few presses, began a run nobody saw. Now no key and no button of a game controller reaches the game before the start
- When one of the game's files did not arrive, the progress of the others wrote over the error, and the page seemed to load forever. With Unity's own loader it said nothing at all. Now the message stays and says what to do
- When the game could not start, Unity's message filled the page with places in the code. The page shows the first line; the rest is in the browser's console

#### Between Two Runs
- After a run, traffic, hazards and sirens on the road behind the menus stayed as frequent as at the end of that run, and the next run started among them. They thin out as soon as the run is over

#### Bends and Hills
- Two traffic cars could pull into the same gap from both sides
- While a very fast run was paused, the autopilot changed lanes too quickly for the speed and turned the car sideways. It takes its time there now
- The skyline's foundations showed as a dark band where the road ran downhill; they dissolve into the glow at the horizon
- The glow of the city in the sky had a seam to the left of the road, which bends would have brought into view
- A steering wheel with force feedback (Windows) no longer takes a hit from the front for one from the side where the road has turned far to the left or right

#### Damaged Cars
- What a dent pushes down stops at the road. Before, a badly dented car sank into it
- The lights of a dented car keep their color. Its tail lamps used to turn orange

#### Long Runs
- Tens of kilometers into a run, lane markings sank into the road and lamps into the cars, because absolute positions are too coarse there. The shaders of the road, vehicles, hazards and lamps now place them relative to the camera (`CameraRelative.hlsl`)

#### Title Screen
- The menu shrank and grew whenever `PRESS START` blinked, and jumped to almost twice its height when the list opened. It always has the same size now, and `PRESS START` stands in the place of the list (`MenuTests`)
- A click on `PRESS START` also pressed what appeared under it, and led straight to the high scores. It only opens the list now
- Narrow windows cut the title off, a phone held upright after "MIDNIG". It gets smaller now to fit

#### Pause Menu
- **Enter** did nothing until an arrow key had selected an item. The menu opens on RESUME now, so Enter goes straight back to the run
- Whoever paused while still on the gas saw the selection race through the menu on its own, and Enter could end the run. Unity moves on for as long as a key is down; now only a new press counts, one step each, and up stops at RESUME, so being on the gas again before Enter is safe as well. In the half second after a pause that waited for a slide, keys still meant for the car are ignored
- A look into the settings does not move the selection
- With PAUSE bound to Enter or Space, that key only ever resumed. In the menu it presses what is selected now
- Gamepads: the left stick works in the main menu and the mode selection too, and in browsers the D-pad in the pause menu (`MenuStick`, `MenuStickTests`)

#### Settings, High Scores, Credits and Crash Summary
- In the settings hardly anything showed what the keys had selected, and in the high scores and credits **Enter** did nothing until an arrow key had been pressed. All of them show their selection with a white border now, and **Enter** leads back from the high scores and the credits right away (`RowSelection`, `MenuTests`)
- Settings: up and down lead from row to row, left and right change what is selected. Tabs open at once, sliders move step by step and keep going while the key is held (`KeyRepeat`, `KeyRepeatTests`), Enter flips a switch, takes the next choice or asks for a new key. After a click, the keys go on from there
- The settings window did not have the same size on every tab, and a tab could open scrolled down. It keeps its size now, and every tab opens at its top
- The main menu's items moved by two pixels with every step, because the selected one was higher. All have the same height now
- After a crash, the keys never reached MAIN MENU. Down selects it now, and the summary waits for as long as it is selected
- Nor did they reach BACK in the mode selection. Up and down lead from the modes to START and BACK now, and to the modes again. The mode that is selected has the white border, and Enter still starts it right away
- The mode selection opened on NIGHTFLOW after every start of the game, and every reload of the page. It opens on the mode that was played last now
- If **Enter** and a steering key fell into the same slow frame, the run started in the mode next to the one that was selected
- Braking or steering closed the crash summary. Only the gas does now, so the way to MAIN MENU no longer closes it
- Rebinding: pressing Enter twice quickly made Enter the new key. The question for a new key takes none in its first 0.3 s, and Backspace and the gamepad's B cancel it like Escape
- From six saved runs on, the high scores were higher than the window, and everything in them was squashed. Ten runs fit now
- A filter with fewer runs made the high scores smaller, so that the filters moved away from under the mouse. The screen keeps its size now
- The high scores' REDLINE filter could not be read while it was open
- The main menu called the high scores LEADERBOARD. They have one name now
- The settings' drop-downs were too low for their text: "High" lost the lower part of its g. They have one frame now instead of two, one inside the other
- The lists that a click opens under QUALITY, HUD SCALE and SPEED UNIT had Unity's own look: almost white, with a blue bar under the mouse. They look like the rest of the settings now
- In such an open list the first arrow key jumped to the top or the bottom entry, wherever the current choice was. It goes on from that choice now
- On the way from one menu to another, one frame showed neither of them, or both: a flicker wherever the game runs slowly. `MenuController` switches all windows in one place now, and in the same frame
- MAIN MENU opens the main menu while the screen is still black. A second Enter, or a double click, pressed what stood there before anybody could see it. Nothing can be pressed there now until the menu can be seen
- A click in the settings or the high scores is heard now, like the keys
- Four things in the menus made no sound: RETRY after a crash, choosing from the list of a drop-down, the new key for a control, and a click on the mode that was already selected. They click now like the rest
- With ten runs, the high scores reached over the `AUTOPILOT` sign, which could be read right behind BACK. The multiplier and the signs at the bottom centre are hidden now while the high scores or the settings are open

#### Displays on the HUD
- The `MULTIPLIER UP!` pop-up stood to the right of the middle, and a driving hint moved off it when its text changed: Unity does not always work out a percentage `translate` again when an element changes its size. The multiplier shared a row with the score and moved to the right as that got longer. Multiplier, pop-up and hint now form one column, which the layout keeps in the middle, so they cannot cover each other either
- Up to three `MULTIPLIER UP!` pop-ups piled up in front of the road ahead. Now there is one, right below the multiplier, and it stays on when the rounded multiplier jumps up again (`NotificationTests`). It no longer repeats the number: the live one is right above it, and at speed the two differed more than half of the time
- `DAMAGE` and the speed unit were lost in front of the lit skyline. Both displays have a solid background now
- The distance and the second line of the driving hints were hard to read there, too. Both are larger now and on a solid background
- Distance and speed share one box. At high speed the number and the line above it turn magenta, no longer the frame; with the speedometer switched off, the box holds only the distance
- The lane dots have a solid background too, and are centred below that box
- With SHOW FPS on, the statistics covered distance, speed and lane. They are one line at the top edge now, and the displays begin below it (`HUDTests`)
- The bar under `DAMAGE` was full at the start and got shorter with every hit. It starts empty now and fills up
- The five marks below the speed, for 100, 160, 220, 280 and 340 km/h, were never visible: they had no size and no color
- The damage box was meant to flash when the car gets hit, but never did: Unity ignores the kind of animation it used. It turns red at once now and fades back
- The multiplier was meant to jump up when it rises, but did so for a single frame only. Now it is larger and white for a third of a second, long enough to see
- In narrow windows, the warning on the left covered cars and wrecks ahead when the HUD size was Large. It ends at about the horizon now, as at the normal size

#### Warnings on the HUD
- `EMERGENCY VEHICLE`, `EMERGENCY APPROACHING` and every other warning could hardly be read: small red text on see-through red in front of the lit skyline, or on nothing at all under the car. It is larger now, white on a solid plate, and stands still: only the icons flash
- `EMERGENCY APPROACHING` blinked while an emergency vehicle drove two lanes over, right at the edge of the detection cone. The cone now widens for one that has been detected
- `EMERGENCY APPROACHING` ignored the HUD scale setting, and its arrow lay over the back of the car; it sits lower now, right above the `AUTOPILOT` and `BOOST` boxes
- In narrow windows the driving hints covered the warning on the left; it sits lower now
- Warnings no longer show behind the menus or after a crash, where nobody can act on them

#### Effects
- Two systems wrote the motion blur, colour fringe and vignette values, and the last one to run won; the darker edges in tunnels were lost that way. `PostProcessingSyncSystem` is now the only one

#### Browser Version (WebGL 2)
- Neon wires exploded into white blobs with multisampling: pixels shaded just outside a triangle have negative edge coordinates, and the glow grew without limit there
- Bloom washed each car out into a glowing ball; vehicle, lane-marking and hazard glow is lower, and colors brighter than white keep their hue
- Lane markings, tunnel walls, overpass pillars and barriers faced away from the camera and were invisible; edge lines cut the inside of bends by up to 1.4 m; dashes varied from 0.3 to 4.5 m and are now all about 3.6 m long
- Tunnel and overpass meshes were never removed and piled up for the whole run; the tunnel ceiling hung 5 m above its lights and let the city shine through
- The road climbed or sank without limit (hundreds of metres within 10 km); it stays within about 50 m now
- Hazards were solid along the map's axes instead of the way they are drawn: on a bend a hazard passed with up to a metre to spare could count as a hit, and a wreck lying across the road could be driven through at both ends. Boxes now turn with the road and the hazard, and wrecks no longer reach into the next lane
- Small HUD text was hard to read in a browser window, the credits page was empty, and the moon had a jagged edge
- The page's *Full screen* button covered the distance for two seconds whenever the mouse moved. It is in the bottom right corner now, where the game shows nothing; in narrow windows it moves up, clear of the lines at the bottom
- Cars, hazards and lights rode up to 0.45 m above or below the road on slopes, and the ghost up to 11 m from its real place: all of them now use `SplineUtilities.ParameterAtZ`
- Emergency vehicles drove beside the road instead of in a lane
- Traffic slowed for a hazard or an emergency vehicle and never sped up again; cars drove through each other; cars that outran a slow player counted toward the traffic limit forever and left the road empty
- Ghost mode never showed a ghost: recording never started. It now replays the previous run's path
- Moon, stars, ground fog, speed lines and tire smoke were outside the view distance, drawn in the wrong order or never emitted
- The leaderboard was always empty, the settings for speedometer, damage display, HUD scale and km/h or mph did nothing, and several symbols were missing from the font
- A wreck coasting into the next road segment earned the perfect-segment bonus; the crash camera rose through tunnel ceilings

#### Smooth Play
- Lane changes crawled: the lateral position step was multiplied by `dt` twice (~0.03 at 60 fps), so a lane change took ~18 s and depended on the frame rate. Lateral motion now integrates properly in fixed sub-steps (identical at 30/60/144 fps) and the lane spring tracks the lane-change blend's velocity, so the car follows it without lag
- Holding a steering key never moved the car: `m_input = 1 − |steer|` switched the lane spring off at full steer. Steering now moves the car
- The car stayed permanently crooked after every lane change: yaw integrated steering with nothing pulling it back. The tyres now align the nose with the direction of travel; yaw is wrapped, so a full spin settles facing forward
- The attract-mode autopilot weaved between the two centre lanes forever (it steered against the road centre, past the lane-change threshold). Lane magnetism centres it now; it only leans below the threshold and changes lanes by request
- Taking the wheel from a fast player, the autopilot stood on the brakes toward its 35 m/s cruise; it now eases down at 4 m/s² from the handed-over speed, looks hazards up 2.5 s ahead instead of a fixed 80 m, and drives with 2x grip so attract mode never slides
- A lane-change abort snapped the car back (the target jumped to the old lane); the car now turns round where it is, and its lane never flips to one it didn't reach
- Traffic lane changes were advanced twice per frame (SteeringSystem and TrafficMovementSystem) and ran at double speed
- Overpasses launched the car skyward: OverpassSystem added the elevation offset to the car's height every frame (the road surface isn't raised there). It no longer moves the car, and the camera's overpass lift eases to a target instead of drifting up forever
- The car could drift off the road surface on pitched segments; it now settles onto the road at ride height. A sliding wreck stops at the barrier instead of sliding off the road
- Chase camera: smoothed its world position, so it fell further behind the faster the car went (16 m extra at 80 m/s) and swooped in under braking; it now smooths its offset and follows the direction of travel (no orbiting during spins), all damping is exponential (frame-rate independent), and it cuts to the chase position when the car is reset under the crash fade instead of swooping during the fade-in. CameraSyncBridge no longer double-smooths the FOV
- The autopilot was refused lane changes far too often at speed: the blocked-lane window grew to 1.5 s of closing speed (170 m at 100 m/s) for anything in the target lane; it now covers only the road closed during the change (the same window hazard fairness keeps clear)
- Traffic and hazards spawned at fixed distances and would pop in under the car's nose at speed; they now spawn at least 1.6 s / 2 s of travel ahead
- The engine never revved on throttle and the tyres never squealed: nothing wrote `EngineAudio.ThrottleInput` or `TireAudio.SlipRatio`
- The drift-recovery bonus could never fire (it read the yaw on the drift's last frame, already under the exit threshold); it now uses the drift's peak angle
- The HUD rebuilt its speed-tier dots and reformatted every label every frame; it now allocates nothing per frame (no GC hitches)
- Holding the brake froze the car's speed for good: the brake skipped the pull toward the pace, so once below the momentum floor nothing raised it while the floor kept climbing (a permanent cruise control that switched the momentum off). A held brake now trails the rising floor
- Emergency vehicles yanked the car sideways: their yield offset went into the lane target raw and jumped whenever the vehicle entered or left the detection cone, cut across behind the car or a steer key overrode it. With the lane spring following its target properly, each jump loaded the tyres like a violent lane change (slides from ~80 m/s, run-ending crashes at 120 m/s the driver did nothing to cause), and in an edge lane it aimed the car past the barrier. The yield now moves at most 1.5 m/s and never aims past the road's soft edge
- A lane change started or finished with the key still held (held into a blocked lane until it cleared, or held through arrival) kicked the car back toward the old lane first and slid ~20 m/s earlier than a tapped change: the in-lane lean's rate was fed to the lane spring's damper. The lean and the emergency yield now move the target's position only, along their exact paths through each frame
- Forks compounded: each one cut `LaneFollower.MagnetStrength` by 30% for good, so the attract-mode car swung further past every lane change the longer the menus ran. The fork's reduction is now applied per frame and ends with the fork. The fork camera pull-back was added per frame (3 m at 30 fps, 15 m at 144 fps); it is now a 2 m level
- Crash camera recoil was re-added every frame from the crash impulse, which nothing cleared on a crashed car (11 m at 60 fps, 27 m at 144 fps during the slow-motion impact, then a rubber-band back). Impulses now last one frame and the recoil is one kick per collision
- Speed lines streamed along the car's nose instead of the direction of travel the camera faces, sweeping across the screen in slides and through the crash spin
- The game assembly did not compile (14 errors, verified against the real Unity 2022.3, Entities 1.0/1.3, Collections 2.x and URP 14 sources): ForkSystem and TrafficAISystem declared a local again inside a nested scope (CS0136); six systems (CollisionAudio, Music, UIAudio, GhostRender, DailyChallenge, HUDUpdate) assigned through the indexer of a `DynamicBuffer` foreach variable (CS1654); SaveSystemBridge wrote `LeaderboardState.EntryCount`, which doesn't exist (now `TotalEntries`); ParticleRenderSystem's `Entities.ForEach` lambda put an `in` parameter before a by-value buffer (no generated delegate matches); PerformanceStatsSystem used `SystemAPI` in static methods (EA0006). The runtime (editor, player, Linux editor and development player configurations), editor and test assemblies now all compile against API stubs checked symbol by symbol against those sources
- Emergency yield and lane changes fought: yielding toward the edge and then moving over into the edge lane ran the target into the soft edge while the spring still chased the lane change's speed (usage 1.5 at 100 m/s, against 0.87 for the change alone), and a yield still crossing over when a change started (the vehicle switching sides) added its rate to the change's own lateral speed (slides from 60 m/s, a squeal under the autopilot at 85 m/s). The yield now holds still while a timed lane change (the autopilot's) is in flight; a change the way it points takes it over (it fades out with the blend, its rate fed to the spring, so the change ends exactly in the new lane), and one pointing back at the lane being left stays applied (fading it would add its width to the change). Over a sweep of emergency-vehicle passes, lane changes up to 100 m/s no longer slide

#### Flow In and Out of Gameplay
- The crash fade to black never appeared: the fade overlay starts `hidden` (`display: none`) and nothing ever showed it, so the summary popped over the live game and the vehicle reset happened in plain view. It is now shown while the crash flow runs, follows the flow's alpha exactly (its CSS transition restarted every frame and lagged ~0.5 s), sits under the summary panel instead of covering it, and lets clicks through as soon as the menu under it can be seen
- The Space/Enter that started a run (or S/W used to navigate a menu, or the key that dismissed the summary) grabbed the wheel the moment the menu closed, starting the run with a handbrake drift or a brake. Takeover now needs a fresh input once every control has been released
- Idle handoff waits 15 s (was 10 s): with the pace carrying the car and magnetism holding the lane, riding a clear straight needs no input and was mistaken for walking away
- High scores from fast runs were silently dropped: save validation rejected any max speed above 100 m/s; the bound is now a plausibility limit (400 m/s)
- The per-frame score cap (50) would eat score at uncapped speeds and low frame rates; it is now a rate (5000/s)
- Pausing drained the run's momentum and could catch a slide: the autopilot under the pause menu eased the car down to 126 km/h, so every pause cost tens of seconds of build-up (or shed speed on purpose), and its double grip rescued a slide the driver had lost. A suspended run (pause, idle) now keeps its speed under the autopilot (up to ~306 km/h, scaled down on worn tyres so even a hazard-dodging lane change in the tightest bend stays below the tyre squeal; a run paused faster is brought down to that at 8 m/s²) so resuming picks the run up where it was left, and a pause asked for mid-slide waits until the car is back in hand (dropped if the slide ends the run)
- RESTART from the pause menu reset the car to 72 km/h in place, but the autopilot kept its old working speed and floored it to ~170 km/h behind the fade-in (a new run could start at 160 km/h); its working speed now never sits above a car something else has slowed. The camera also eased in from the old speed's framing during that fade-in; it now cuts through the black of every vehicle reset, not just a crash's
- A throttle or steer still held from the crash dismissed the summary the moment it was allowed to; it now takes a fresh press of the gas
- The autopilot drove straight over loose tyres and cones (their threat never cleared its escape margin), and every hit under it wore the car's components (ComponentFailureSystem, unlike DamageSystem, never checked for the autopilot): after a 30 s pause at speed ~90% of runs were handed back on failed tyres, and attract mode wore them out within a minute or two. The autopilot now wears nothing and changes lanes for anything it would reach within 1.6 s
- The autopilot asked for a hazard-dodging lane change once and then waited 3 s: when the escape lane was blocked (traffic alongside, often), SteeringSystem dropped the request and the car ran over what it meant to dodge, ~11 hits a minute under a late-run pause (each costing 30% of the speed: the held 306 km/h was down to ~190 km/h within a minute). It now asks every frame until the change starts, tries the other side in turn when that is a way out too (leaning toward the clearer side meanwhile when the threat is serious enough to lean for), and its 1.6 s cooldown starts with the change itself. Simulated with traffic: ~5 hits a minute late in a run, ~2 mid-run, ~0.2 in attract mode (from ~11, ~8 and ~1.5)
- The autopilot's own lane changes took the player's quicker time below ~67 m/s, which asks for more lateral speed than the tyres give: a worn car held under the pause menu at ~50 m/s squealed through its dodges (failed tyres: usage ~0.9). Its changes now take the full second near the speed its tyres can hold (no extra time in attract mode), so no wear a running car can carry squeals at any held speed. A run paused faster than that speed came down at the 4 m/s² comfort rate and could chirp or briefly slide in tight bends for seconds; it now sheds that excess at 8 m/s² (a pause at up to ~1.2x the hold speed never slides)
- A pause asked for mid-slide gave no sign it had been heard, a second press cancelled it, and if the slide was caught between the presses the second one resumed the pause that had just opened (and started the 5 s cooldown). The request now latches, the HUD shows `PAUSE QUEUED`, and a press in the half second after it opens is ignored
- The pause menu had no way back to the title screen (only QUIT, which closes the game); it now has MAIN MENU, which abandons the run under a quick fade
- Fork magnetism snapped from 70% back to 100% in one frame at the fork exit, stiffening the lane spring by 43% mid lane change (a change ending there slid from ~101 m/s instead of ~108); it now eases back at 1/s
- The lane target's per-car state (lean, emergency yield, fork recovery) survived a crash and steered the reset car; it is cleared while the car is crashed, so the reset car settles straight into its lane
- The tyre load froze at its crash value: the skid squeal played at full volume through the slow motion, the fade and the whole summary, the HUD kept flashing `LOSING GRIP` and the fringe stayed on. The load now dies away with the wreck's slide and the grip warning stops at the crash


#### Late-Run Difficulty
- Traffic speed grew +2 m/s per km without a cap and overtook the player after ~28 km, emptying the road at the top end; it now follows the curve and is clamped below the player's top speed
- Emergency vehicles were locked to 45 m/s, so they never caught a fast player and the two that spawned sat behind forever, blocking new spawns; they now overtake at player speed + 12 m/s and despawn if they fall 400 m behind
- Track heading was an unbounded random walk (median 1.4 km lateral drift by 10 km, road turning past 90° in a third of 40 km runs); the road now never turns further than 32° from +Z
- Hazards were placed on world-axis lanes at y = 0 and ended up off the road as soon as it curved away; they now sit on the road spline
- Traffic spacing was checked against world-axis positions instead of the on-road spawn point
- Hazard layouts could form unavoidable walls: random lanes blocked three or four lanes within one lane change of road in 19 of 30 simulated 3 km runs at the original hazard rate, and in all of them at late-run rates; with the fairness rule, none
- Crashed cars could poke into the neighbouring lane through lateral jitter; jitter now stays inside the lane
- Adaptive difficulty never adapted: nothing called `OnRunCompleted`, so `RunsCompleted` stayed 0 and the modifier was stuck at 1.0 forever. CrashSystem now reports every player-driven run, with its score-per-meter multiplier and hazards dodged/hit (hits were never counted). Autopilot time no longer feeds the multiplier average, and the range is narrowed to 0.6–1.5x because it now stacks on the in-run curve
- Traffic AI, lane blocking and steering read hazard lanes from world x, which stopped matching once hazards were placed on the curving road; they now use the stored lane
- Autopilot judged "hazard in my lane" by world x within one lane width and dodged by the sign of x, so on curves it reacted to hazards in other lanes, missed ones in its own, and swerved the wrong way. It now reads lanes (`Hazard.Lane`, its own lane or its committed lane-change target), skips hazards already hit, and escapes to the clearer neighbouring lane (ties toward the road centre), braking instead when no neighbour is safer. Rules live in `AutopilotLogic`, covered by `AutopilotLogicTests`

#### Continuous Play & Autopilot Handoff
- **GameFlowLogic** - Pure, unit-tested rules for the continuous loop: pilot arbitration (menu → autopilot, idle → autopilot, control input → player), crash-phase timing, coasting speed, and fresh-run defaults; covered by `GameFlowLogicTests`
- **Attract mode** - The car drives itself from the first frame under the main menu; the player's first control input hands over the wheel and starts the scoring run. Releasing every control for 15 s hands the wheel back to the autopilot with the score frozen (not lost); the next input resumes it
- **In-place vehicle reset** - CrashSystem performs the post-crash reset (damage, component health, soft-body deformation, drift, collision state) without a scene reload and engages the autopilot; the same path serves Retry, Restart-from-pause and Menu-from-summary
- **RunResultSaveSystem** - Finished runs are submitted to the local leaderboard when the crash summary appears; the summary panel now shows "New High Score" and rank
- `Autopilot.Reason` / `Autopilot.HumanInputDetected`, `SteeringState.LaneChangeRequested/LaneChangeDirection` (autopilot lane changes now go through SteeringSystem's blocked-lane check), `GameState.VehicleResetPending`, `UIState.AutopilotActive` (HUD autopilot indicator is finally wired)
- `CameraState.DistanceOffset/TargetOffset/FOVOffset/YawOffset` consumed by CameraSystem (fork pull-back, overpass elevation follow, tunnel FOV squeeze, screen-space signaling)

#### Atmosphere Overhaul
- **AtmosphereController** - Runtime owner of global distance fog (dense indigo exp2 fog with slow density "breathing") and the night skybox; builds no longer depend on editor-baked lighting settings
- **GroundFog shader** (`Nightflow/GroundFog`) - Animated fbm smoke noise, per-vertex density, neon tint, blends into global fog; now used by GroundFogRenderer
- **NeonVertexGlow shader** (`Nightflow/NeonVertexGlow`) - Additive vertex-color glow with partial fog influence; used by city skyline windows, star field, and moon halo so distant city lights read as soft halos in the haze
- **Light fixture rendering** - Streetlight poles, glowing lamp heads, and tunnel lights generated by ProceduralLightMeshSystem are now actually drawn by ProceduralMeshRenderer
- **StreetlightSpawnSystem** - Spawns sodium streetlights on alternating road sides every 43 m (four lane dashes) and fluorescent ceiling strips in tunnels, culled behind the player with the track; previously no LightSource entities were ever created, leaving the entire light-fixture pipeline dead
- **Always Included Shaders registration** - Setup wizard and play-mode auto-setup register all runtime-found Nightflow shaders in GraphicsSettings so player builds don't strip them

### Changed

#### Loose Steering
The car sat in its lane as if on rails. A lane change was a fixed move of up to a second, which was refused whenever anything was in the next lane within a second or so of driving: in dense traffic, two presses out of three did nothing. So cones in plain sight could not be dodged. Now the driver's hands move the car (`PlayerSteering`):
- Nothing refuses a press. The car moves at once and is out of the way of a cone after a quarter of a second, up to 60 m/s. At 45 m/s, steering 10 m before the cone is enough
- A tap is worth one lane, a second tap another one (but not a tap made later because the car is still waiting for room), and the other key takes the car back at any time. Held on, the car keeps going across the road; each lane catches it only a little
- Where somebody is in the way, the car goes over as far as it can without touching them, waits there and goes on as soon as there is room. Before, it leaned 0.9 m and stayed. From there, the other key is the lane on the other side at once
- What is in the car's own path never holds it. Trapped between something right ahead and a car beside it, it squeezes past the car and they rub doors, instead of hitting what is ahead
- Beside a cone it has just got clear of, the car stays there until the cone is past, also with the key let go or steered back too early
- In dense traffic at 60 m/s the number of hits falls from 24 to 13 a minute, and those on cones, tires and debris to less than half
- The other steering key counts at once, even while the first one is still held, and so does a tap between two frames (`SteeringKeys`). The tap that takes the wheel from the autopilot already steers
- A handbrake pulled during a dodge no longer keeps the car in front of what it is dodging
- The camera follows a lane change a moment later, so the car is seen to move
- A close pass is judged while the cars are side by side, not by how close behind or in front of the other one the player changes lanes. So a swerve round a car at the last moment is one too. The short slide of a quick lane change is no slide save
- When the autopilot takes over in the middle of a lane change, it brings the car home without a jolt
- The autopilot, traffic and emergency vehicles change lanes as before
- `PlayerSteeringTests`, `SteeringSystemTests`, `SteeringKeysTests`

#### Clean Wireframes
- The road is a violet grid of lane-wide squares, lined up with the lanes, instead of rows of triangles (`RoadGrid`). Its lines only run along and across the road, so they stay clean at speed. Lane dashes, barrier posts, tunnel ribs and overpass posts share its rhythm, and it carries on unbroken from one road segment to the next
- Everything is built from dark panels with glowing outlines (`WirePanels`): the diagonals between the triangles of a panel are gone, on barriers, tunnels, overpasses, light poles and hazards too
- Panels are solid, so what is behind a car or a barrier no longer shines through it. The ghost still can be seen through
- Lines have a width in meters, as on the real thing, instead of about a pixel at any distance, and their glow no longer depends on the size of the triangles. The lines of the road fade in the distance instead of flickering
- Cones, tires and barriers have fewer lines. From afar, all hazards are as easy to spot as before. Debris is closed on top
- Street lamps sit at the ends of their arms, are evenly spaced and always change sides, also where two road segments meet
- Covered by `RoadGridTests` and `MeshGenerationTests`

#### Roadside City
- The mesh-based building, city light and skyline systems are switched off (`[DisableAutoCreation]`): nothing drew their output, and they cost time every frame. `CitySkylineRenderer` draws the skyline

#### No Top Speed
- `GameConstants.MaxForwardSpeed` (80 m/s) is a reference speed, not a cap; traffic stays under 65% of it, so the player pulls further ahead of traffic as the run builds
- `DifficultyCurve` no longer carries the capped base cruise speed (`BaseCruiseSpeed`, `ApplyCruiseAssist`); the uncapped pace in `VehicleDynamics` replaces it. Unused `GameModeSystem.GetSpeedLimit` / `GetRedlineAccelerationModifier` removed
- Redline: pace climbs 1.3x faster with a 1.6x throttle boost. Freeflow: no pace climb and no brake floor (still no top speed)
- Lane magnetism edge stiffness 20 → 60 so a sliding car is held on the road

#### The World Never Stops
- Menus (main, mode select, settings, credits, leaderboard, pause) are overlays: they no longer zero the time scale or flag `IsPaused`; the autopilot drives underneath and menu navigation can never grab the wheel. `IsPaused` now means exactly "the pause menu is open"
- Crash flow has a single owner (GameStateSystem); ScreenFlowSystem only mirrors flags to the UI, and the game-over panel only shows once the fade to black completes. A crashed vehicle coasts along the track (never below 8 m/s) instead of freezing
- The autopilot drives through the normal input → steering → lane magnetism → movement pipeline (the separate `AutopilotActiveTag` movement branch is gone; the tag is informational). While it drives, no score or risk events accrue and it takes no structural damage, so the self-playing loop can run unattended without entering the crash flow
- Hazard and emergency spawners keep the world alive in every state instead of stopping when no run is active
- Damage-based lane-magnetism penalty now follows the spec formula (`ω × (1 − 0.5·D_side)`) instead of clamping above the default
- Ghost vehicles only spawn in Ghost mode
- AtmosphereController re-asserts the fog and skybox binding every frame and syncs the skybox horizon haze to the fog color; GroundFog, skyline, star and moon renderers re-acquire the camera when it is created after them

#### Neon Wireframe Pipeline
- ProceduralMeshRenderer now binds the custom `Nightflow/NeonWireframe` and `Nightflow/NeonEmitter` shaders (previously fell back to stock unlit shaders, losing vertex colors, glow, and wireframe edges entirely)
- ParticleMaterialProvider now binds `Nightflow/NeonParticle`, `Nightflow/SmokeParticle`, and `Nightflow/SpeedLines` so per-particle instanced colors work
- All world shaders (wireframes, road, emitters, particles, ground fog) now sample URP distance fog; additive glows dim into the haze with distance
- Denser atmosphere defaults: global fog density 0.002 → 0.008 with indigo tint, ground fog opacity 0.7 → 0.85 with 10 layers, bloom threshold 0.8 → 0.65, bloom intensity 1.5 → 2.2, wireframe glow 2.0 → 2.5
- Night skybox horizon haze strengthened to match the global fog palette

### Fixed
- Compile errors: duplicate `CrashReason`, `CollisionEvent` (particle buffer renamed `CollisionEffectEvent`) and `LeaderboardEntry` (network record renamed `NetworkLeaderboardEntry`) types in `Nightflow.Components`; `SteeringState` lacked the lane-change request fields AutopilotSystem wrote; `SplineSample` has no `Up`; `LightEmitter.Color` assigned a `float4`; `SystemAPI.Query` calls with eight type arguments; `RefRO` of zero-sized tags in queries; `SystemAPI` used in a helper without a `SystemState`; `ref` passed from `RefRW.ValueRO`; missing `using` for ScreenFlowSystem helpers
- After the first crash the car stopped forever: `CrashedTag`/`AutopilotActiveTag` were never removed, damage/score/health were never reset, and player input froze the vehicle
- Two crash-flow state machines advanced the same timer twice with different durations; the pause overlay hijacked the main menu (`IsPaused` was set by every menu)
- ComponentFailureSystem set `IsCrashed` directly, bypassing score finalization and the crash flow; it now requests the crash and CrashSystem owns it
- `EntityArchetypes.Initialize` was never called (ghost spawn used an invalid archetype)
- Mode selection was never applied to `GameModeState`; the Settings screen always returned to the main menu even when opened from pause
- Duplicate HUD writer (HUDUpdateSystem) fought UISystem with different speed-tier thresholds and an ever-growing survival timer
- Ordering attributes that crossed the OrderFirst bucket (ignored with warnings) removed
- Second review pass, compile errors: duplicate `GetPotentialRank`, ambiguous `AudioListener` (SaveManager) and `Random` (AudioManager), non-existent `SaveManager.SaveSettings()`, `LightEmitter.Falloff`, a single-type query deconstructed into a tuple (HeadlightSystem), foreach iteration variables passed by `ref` (spark/smoke/speed-line/music systems), a `WireframeRender → Lighting → Reflection → WireframeRender` ordering cycle, and managed arrays inside Burst-compiled mesh generators (road, vehicle, hazard, overpass) and the tire-smoke wheel table
- Second review pass, runtime: cars, hazards and the bootstrap's first kilometre of road were never given mesh data or vertex buffers (invisible) — `ProceduralMeshInitSystem` now adds them; `EnvironmentState`, `OffscreenSignal`, `DifficultyProfile`, `SirenAudio`, `CollisionEffectEvent` buffers and spark/speed-line `ParticleEmitter`s were never created, leaving the fork/overpass/tunnel effects, off-screen threat signals, adaptive difficulty, sirens, impact flash, sparks and speed lines dead; the crash flash and impact flash queried `GameState`/`CollisionEffectEvent` on the wrong entity; environment systems queried `CameraState` on the player instead of the camera; `CityGenerationSystem` performed structural changes while iterating a query (now uses a command buffer); several systems queried `Unity.Transforms.LocalTransform`, which no Nightflow entity carries
- Particle materials never enabled GPU instancing, so `Graphics.DrawMeshInstanced` failed and tire smoke/sparks/speed lines did not render
- Play-mode auto-setup never enabled `renderPostProcessing` on cameras it created, silently disabling bloom and all post effects; it also never created a ParticleMaterialProvider
- `CreateEmissiveMaterial` preferred the built-in `Particles/Standard Unlit` shader, which renders broken under URP; URP-compatible shaders are now tried first
- Five shader `.meta` files had invalid GUID lengths (33-34 hex chars instead of 32)
- `NightSkybox` was missing the `RenderPipeline = UniversalPipeline` tag
- Documentation incorrectly stated HDRP; the project is URP throughout
- Light fixture housing boxes had all-zero UVs, rendering nearly invisible under the UV-radial NeonEmitter shader; box faces now span the full UV quad
- AtmosphereController no longer leaves RenderSettings.skybox pointing at a destroyed material, and only writes RenderSettings per-frame in play mode (no edit-mode dirty-scene spam)
- Light fixture mesh cache is version-checked against entity reuse and evicted when fixtures are culled (previously unbounded growth over an endless run)

---

## [0.1.0-alpha] - 2026-01-02

### Added

#### Core Systems (MVP Phases 1-11)
- **Vehicle Movement System** - Forward movement, drift, yaw dynamics with lane magnetism
- **Track Generation** - Procedural Hermite spline-based freeway generation
- **Lane Magnetism** - Smooth lane-following assist with configurable strength
- **Lane Change System** - Smoothstep-based lane transitions
- **Handbrake Drift** - Drift mechanics maintaining minimum forward velocity (8 m/s)
- **Collision System** - Zone-based collision detection
- **Impulse Physics** - Impact-based physics responses
- **Damage System** - Zone-based damage (front/rear/left/right)
- **Crash Detection** - Crash loop with instant reset and autopilot recovery
- **Traffic AI** - Lane decisions, movement, and behavior
- **Emergency Vehicles** - Ambulance/police with sirens and yielding behavior
- **Hazard Spawning** - Road debris and hazard generation
- **Off-Screen Signaling** - Warning indicators for approaching hazards
- **Scoring System** - Score calculation with speed tiers and risk multipliers
- **Camera System** - Chase camera with dynamic positioning
- **Wireframe Rendering** - Neon wireframe visual style
- **Audio Systems** - Engine, collision, siren, ambient, and music layers
- **Autopilot System** - AI driving during post-crash recovery
- **HUD Overlay** - Speed, score, damage indicators
- **Replay System** - Input log recording and deterministic playback

#### Post-MVP Features (Complete)
- **Soft-Body Deformation** - Spring-damper physics for visual mesh deformation
- **Component Failures** - Suspension, steering, tires, engine, transmission failures
- **Progressive Handling Degradation** - Per-component handling effects
- **Cascade Failure Detection** - 3+ component failures trigger crash
- **Reflections / SSR** - Distance-based headlight reflections, emergency light bounce estimation, screen-space reflections
- **Procedural City** - GPU-light buildings (256 buildings, 512 impostors)
- **City LOD System** - Aggressive LOD (LOD0=50m, LOD1=150m, LOD2=400m, Cull=600m)
- **City Skyline Renderer** - Star field and moon rendering
- **Input Rebinding** - Full input rebinding support
- **Logitech Wheel Support** - SDK integration with force feedback

#### Post-MVP Features (Framework / Deferred)
- **Ghost Racing** - Async multiplayer using recorded input logs (framework only — ghost entity spawn not implemented)
- **Live Spectator Mode** - 7 camera modes (camera logic implemented, requires multiplayer infrastructure)
- **Leaderboards** - Multiple categories (framework only — no backend integration)
- **Network Replication** - Input-based deterministic replication (framework only — no transport layer)
- **Daily Challenges** - Procedurally generated challenges (deferred to v0.2.0 — fully implemented but awaiting core loop validation)
- **Adaptive Difficulty** - Skill-based scaling (deferred to v0.2.0 — awaiting gameplay data)

#### Architecture
- 131 C# source files organized in modular ECS architecture
- 21 component files defining 60+ component types
- 75+ systems across Simulation, Presentation, Audio, UI, Network, and World groups
- 20+ entity tags and 10+ buffer types
- Configuration-driven design with JSON and C# config files
- Burst-compiled hot paths for performance
- Deterministic simulation for replay playback (ghost racing and network replication deferred)

#### Documentation
- Complete technical specification (SPEC-SHEET.md)
- 11 detailed spec documents covering all systems
- Build system documentation with CI/CD integration
- Editor setup wizard for one-click project configuration

#### Build System
- PowerShell build scripts with batch wrapper
- GitHub Actions CI/CD pipeline
- Automated installer generation with Inno Setup

### Technical Notes

This is the first public alpha release of Nightflow. Core single-player gameplay systems are implemented. Multiplayer systems (ghost racing, leaderboards, spectator, network replication) are framework scaffolding only and deferred to v0.3.0. The game follows the "no scene reloads" critical rule - crashes result in instant reset with autopilot recovery.

**Known Limitations:**
- Alpha release - expect bugs and balance issues
- Performance may vary on lower-end hardware
- Reflection system uses SSR (hardware raytracing not yet implemented)
- Multiplayer systems are framework only (no server/transport layer)
- Daily challenges and adaptive difficulty deferred until core loop validated

---

## [Unreleased]

### Planned
- Performance optimizations (additional Burst compilation)
- Console controller profiles
- Steam Deck verification
- Additional vehicle types
- Weather effects
- Time of day variations
- Additional track environments
