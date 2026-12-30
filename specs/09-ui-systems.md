# UI & Systems Specification

> Part of the [Nightflow Technical Specification](../SPEC-SHEET.md)

---

## HUD Elements

| Element | Description |
|---------|-------------|
| Speed | Current velocity (km/h or mph); below it, five marks light one by one at 100/160/220/280/340 km/h as the momentum builds |
| Multiplier | Active score modifier with tier indicator |
| Score | Running total with smooth interpolation |
| Damage | A bar that starts empty and fills up with the total damage (orange above 50%, red above 75%; any damage beyond a full bar wrecks the car), and a square for each corner of the car |
| Component Health | Optional detailed component status |
| Distance | Total distance traveled |
| Time | Current run time |

### Layout, as built
- Left: score, damage, warnings. Right: distance and speed in one box, lane below it. In the middle, one below the other in one column: multiplier, pop-ups, driving hint. At the bottom centre: `EMERGENCY APPROACHING`, `AUTOPILOT`, `BOOST`
- The column is centred by the layout, not by a `translate` of -50%: Unity does not always work that out again when a text gets longer or shorter
- Where a narrow window makes them overlap, the other displays are drawn over the column
- Damage, distance and speed, the lane, the pop-ups and the driving hint are on opaque plates, like the warnings: small text has to be read in front of the lit skyline
- The box with distance and speed keeps its width up to 199.99 km, so that it does not twitch while driving. The SPEEDOMETER setting hides only the speed; the distance stays
- The statistics of the SHOW FPS setting are one line across the top edge, in front of the sky. The HUD begins below that line, so it covers no display, whatever their size. The score, the damage and the displays on the right move down a little for it; the column in the middle and the warning on the left stay in place: further down, the driving hint and the warning would hide cars in narrow windows. In windows narrower than 5:4 the last values have no room and are left out
- The driving hint is at most about half as wide as the window (57% at the large HUD size). Its words are clear of the displays on both sides down to about square windows, and it ends above the horizon in windows of 4:3 and wider
- Pop-ups (`NotificationController`) stay for 2 s, up to three different ones at once. A message that is still on screen takes the new value and stays for another 2 s instead of getting a second pop-up
- So far there is one, `MULTIPLIER UP!`, when the rounded multiplier jumps up; at high speed that happens every few seconds. It comes without the number: the live one is right above it
- Below the multiplier there is always room for one pop-up, so the driving hint does not move when one comes or goes
- When the rounded multiplier goes up, its number turns white and grows by a fifth for 0.35 s. A hit turns the damage box red with a white frame for 0.3 s, then it fades back. Both are a `flash` class that the controller sets for that long; the sheet does the rest with transitions, because Unity ignores `@keyframes`
- The web page's *Full screen* button is in the bottom right corner, where the HUD shows nothing. In narrow windows the lines at the bottom reach into it, so it sits above them there. It only shows while a mouse moves

### Phones and tablets
Where a finger is the main pointer of the device (`TouchScreen.IsMainInput`), or on any screen while it is used with fingers, `PhoneLayout` makes the display larger and `NightflowTouch.uss` arranges it for the window.

- The display is 860 units high in every other window. Here a unit is at least 0.8 CSS pixels, which makes the smallest letters 11 pixels high and the smallest buttons 45. So a small window held sideways has fewer units: 425 on a phone of 750x340. A phone held upright should be about 480 units wide, which makes it up to about 1,100 high. Only in windows smaller than 640x288 (sideways) or 320x392 (upright) everything gets smaller still, because the arrangements need that many units
- Classes on the document and on the panel, for the open list of a drop-down: `handheld`, and in small windows `small` with `short` (sideways) or `narrow` (upright, and windows that are hardly wider than high: half of an upright screen beside another app). Small are windows less than 860 units high or less than 1,040 wide, so foldables and tablets held upright, too: there the signs at the lower edge have no room between the driving buttons. `touch` is set while the player uses fingers, not keys or a controller
- In small windows the display stands above the horizon: score, damage, distance and speed in one or two lines at the top; warning, hint and autopilot below them. In upright windows less than about 500 pixels high, such as half of a phone screen, hint and autopilot sign end a little below it. `BOOST`, the lane and the word DISTANCE are left out, and while a siren comes from behind, its own sign replaces the warning: in the same line on a phone held upright, at the lower edge on one held sideways
- Behind menus and the crash summary, the display is not shown at all
- In small windows the buttons of the settings (APPLY, BACK) and of the high scores (BACK) are in the top right corner. Held sideways, menus have two buttons side by side, the high scores two columns, and the settings two in a row. Keys and controllers follow the buttons of these menus: down leads to the one below, right to the one beside (the settings stay a list for them, see Keys in Menus). For fingers no page has to be scrolled, except in `narrow` windows less than about 530 pixels high. With keys or a controller, the page with the key bindings has to be on most phones
- HUD SCALE is not shown in small windows, and for fingers there are no key bindings, deadzone, inversion and vibration in the settings

### Driving buttons
- `<` and `>` side by side in the lower left corner, E-BRAKE, BRAKE and GAS side by side in the lower right one, with GAS, the widest, in the corner. To a thumb each group is one control, on which it slides from button to button: round outside, nearly square inside. What fingers do with them: [spec 02](02-vehicle-systems.md), Touch Controls
- E-BRAKE is the handbrake and has a colour of its own. It never moves, but it is dim while the car is too fast to drift (above 137 km/h, until it is below 130 again, like its hint). Then it only brakes, and BRAKE lights up for it
- They stand on both sides of the car, in upright windows below it, and are nearly transparent. The one that is held gets a white border. A group is at most 300 units wide on a phone held sideways and 240 everywhere else, because a thumb reaches no further on a tablet
- They are only there while the player can drive: not in menus, not after a crash
- The pause button reaches into its corner, so it can be hit without looking. It is dim during the cooldown, and stays lit while a pause is held (`PAUSE QUEUED`)
- The run pauses by itself when the page is hidden or loses the focus (a call, another app, a locked phone, the address bar of the browser) or the phone is turned, also during the cooldown

---

## Design Principles

- Transparent overlay (visible during autopilot)
- Minimal HUD
- No full-screen interruptions
- Information at a glance
- Score smoothing factor: 8.0
- Warning flash rate: 4 Hz

---

## Screen Flow System

### Screens
- Main Menu
- Gameplay
- Pause
- Score Summary
- Settings
- High Scores
- Ghost Select

### Transitions
- Smooth fade transitions
- No loading screens
- Instant state changes

### Title Screen
- `PRESS START` (`TAP TO START` for fingers) blinks until the first key, click or tap. Then the list takes its place: PLAY, HIGH SCORES, SETTINGS, CREDITS and, outside browsers, QUIT
- The menu never changes its size. The list has its room from the start, and `PRESS START` stands in the middle of it. The one that does not show is `invisible`, which keeps its place in the layout, not `hidden`, which takes it out
- The list opens a frame after the key. By then the press of a click on `PRESS START` has been handed out, so it does not also reach the item that appears under it. The release alone does nothing
- The title stands on a red pulse line (`PulseLine`) like the one on the start page of the browser version: it spikes between the words, beats calmly before them and races after them. A light runs along it every 3 s
- The line only gets new shapes when the size of the window changes. In a browser, Unity sends the buffers of the whole HUD to the graphics card in every frame, and shapes that change all the time would add several MB to them. So the light is a bright copy of the line in 128 pieces that only change their opacity, and a dot that is moved
- The line has a transform of its own (`UsageHints.DynamicTransform`). Without it, Unity would copy all of these shapes once more when the menu closes, and add a buffer of 1.1 MB for that, which stays for the run. Dragging the edge of the window can still add such buffers, with or without the line, because the whole HUD is laid out anew in every frame then. Turning a phone once does not
- These shapes have plain colors and no texture: in browsers that draw without a graphics card, textured shapes of the HUD can lose some of their triangles
- In windows too narrow for the title at 72px (less than 920 wide, where the height is 860) it gets smaller, and the line with it

### Keys in Menus
- Every menu shows what is selected, with a white border (cyan in the main menu), and Enter, Space or A presses it at once. The high scores and the credits open on BACK, the settings on their tabs, the pause menu on RESUME, the crash summary on RETRY, the mode selection on the mode that was selected last
- `MenuController` reads the keys for all menus (`MenuKeys`) and hands them to the one that is open. Nothing in the HUD can take UI Toolkit's own focus: that moves on for as long as a key is down, so with the gas still pressed it would race through a menu, and it hardly shows
- Arrows, W A S D, the left stick and, in browsers, the D-pad. One press is one step, and a stick has to come back before it counts again (`MenuStick`)
- The settings and the high scores are screens of rows (`RowSelection`). Up and down lead from row to row, and round. Left and right change what is selected: tabs and filters open at once and go round, a slider goes to the next full 5 % (the sensitivity to the next 0.1) and keeps going while the key is held (`KeyRepeat`), a switch goes on to the right and off to the left, a drop-down takes the neighbour. Enter flips a switch, takes the next choice of a drop-down, asks for a new key, or clicks a button
- A click on a drop-down opens Unity's own list. Nothing is marked in it at first, because letting go of the mouse button chooses what is marked. Up and down go on from the entry that the mouse or the keys have marked, and from the current choice as long as there is none
- In the mode selection, left and right choose a mode, going round, and Enter starts it. Up and down lead to START and BACK, and to the modes again. Starting a mode saves it at once, so that the selection opens on it after a restart of the game or a reload of the page
- In the settings, the high scores and the mode selection, a click or a tap selects what it is on, so that the keys go on from there. If the mouse wheel has scrolled the selection out of sight, the next Enter, left or right only shows it again, because nobody could know what it would change
- The selection moves nothing. Borders take their room all the time, the list of the settings has the same height on every tab, and the high scores keep room for as many runs as ALL shows, whatever the filter
- Every frame shows the window of the open menu and no other. `MenuController.UpdateOverlays` switches all windows and the black cover, after the keys of the frame and by the `GameState`, so there is neither a gap between two menus nor a frame with both
- MAIN MENU, in the pause menu and after a crash, opens the main menu under the black in which the car is reset. It takes neither keys nor clicks until a picture has shown it with half of the black gone
- The windows are not quite opaque, and the settings and the high scores reach over the middle of the display. Multiplier, pop-ups and the signs at the bottom centre are hidden behind them (`covered`)

---

## Pause System

- Pausing allowed
- 5-second cooldown before next pause
- Cooldown visible to player
- Menu overlay during pause
- The simulation never stops: while the pause menu (or any other menu) is open the autopilot drives; the first control input after resuming hands the wheel back
- A paused run keeps its speed: the autopilot holds the run's speed underneath the menu instead of easing down (up to ~306 km/h, scaled down on worn tyres so that even a hazard-dodging lane change in the tightest bend stays below the tyre squeal; a run paused faster is brought down to that at 8 m/s²), so resuming picks the momentum up where it was left
- If the autopilot had to queue behind traffic, resuming brings the car back to the paused speed at 12 m/s², no faster than it can settle in behind the car ahead or reach a hazard in its lane in 3 s. The brake holds this off
- Pause cannot catch a slide: asked for while the car is past its grip limit or well off line, the pause is held (the HUD shows `PAUSE QUEUED`; pressing again keeps it held) and opens once the car is back in hand; a crash drops it. A press in the half second after a held pause opens is ignored, so the second press of an impatient double-tap never resumes it straight away
- The pause menu offers RESUME, RESTART, SETTINGS, MAIN MENU and, outside browsers, QUIT. It opens on RESUME, so Enter goes straight back to the run; a look into the settings does not move the selection. MAIN MENU abandons the run: the car is repaired under a quick fade, and the first input after Start begins a fresh run
- Down leads round to RESUME, but up stops there: W and the stick are the gas as well, and whoever is on it again before Enter wants to drive on, not to land on MAIN MENU. In the half second after a held pause opens no key of the menu counts

---

## Crash Flow

1. Impact detected (or the car slides past the survivable slip angle: `LOST CONTROL`)
2. Slow motion: the world drops to 0.3x for the impact (0.3 s of game time) and eases back to 1x during the screen shake (`TimeScaleDriver` applies `GameState.TimeScale`; never below 0.25x, never zero); the chase camera pulls out and rises to watch the wreck
3. Crash flash effect:
   - Flash-in: 0.05s
   - Hold: 0.08s
   - Fade-out: 0.4s
4. Quick fade to black (the fade covers the HUD and menus but sits under the summary panel)
5. Score summary (breakdown), shown on black
   - It opens on RETRY, so Enter leads on to the next run. Down selects MAIN MENU, up goes back, and neither goes round. These keys only count once it has been open for half a second, because until then they are meant for the car. Escape drives on at any time, whatever is selected
   - It goes on by itself after 7 s, or with the gas after 2 s. A gas pedal or key still held from the crash must be released first. Brake and steering do not dismiss it: S and the stick lead to MAIN MENU. Space and A, the handbrake, press what is selected
   - It waits for as long as MAIN MENU is selected (`ScreenFlowSystem.HoldSummary`)
6. Vehicle reset (no reload); the camera cuts to its chase position under the black so the fade-in reveals a settled view
7. Autopilot resumes instantly, cruising at recovery speed

No loading screens.

### Taking the wheel
- The first control input while the autopilot drives (no menu open) starts the run
- A key still held when a menu closes or the summary is dismissed (Space/Enter to start, S/W to navigate) must be released first, so starting a run never fires a handbrake or brake the player didn't mean
- The run's pace starts at 90 km/h, just above the autopilot's 72 km/h recovery cruise, and momentum pulls the car up to it at no more than 3 m/s², so the takeover itself never jolts the car

---

## Autopilot System

### Activation
- At boot (attract mode under the main menu)
- While any menu is open
- After crash (following the in-place vehicle reset)
- After 15 s without any control input (run suspended, score frozen)

### Behavior
- Lane-following with magnetism
- Cruises at 20-35 m/s in attract mode; holds a suspended run's own speed (up to 85 m/s, times the square root of the car's grip share) under the pause menu or after an idle handoff
- Avoids hazards: changes lanes for a serious threat anywhere in range, and for anything at all (loose tyres and cones too) it would reach within 1.6 s, toward any neighbour with under half the threat; a lane the steering system finds blocked (traffic alongside) is asked for again every frame, trying the other side in turn; at most one change every 1.6 s; leans inside its lane toward the clearer side as a serious threat closes in (also while it waits for a gap); slows for hazards close ahead
- Calm lane changes: 0.45 s and up by its speed well below its hold speed (attract mode), the full second near it, up to two and a half seconds above it (a run paused faster than that slows down first), so even a worn car's dodges stay below the tyre squeal
- Maintains visual flow
- Menu overlay stays active

### Override
- Any player input disables autopilot (ignored while a menu is open)
- Immediate control handoff
- If no run is active (boot, post-crash) the first input starts a fresh scoring run; if a run was suspended by idling it resumes with its score intact
- The autopilot never scores, never takes structural damage or component wear and never crashes, so the self-playing loop runs unattended and a paused or idle run is never handed back damaged

---

## Off-Screen Threat Signaling

### Visual Indicators

| Threat | Signal |
|--------|--------|
| Crashed vehicles ahead | Red/blue strobe leak at screen edges |
| Emergencies behind | Red/white strobe at screen edges |
| Hazards ahead | Warning indicator pulse |

### Implementation
```
Screen-space flare quads positioned by projected edge direction
Intensity proportional to urgency (inverse distance) x strobe pulse
Fade as threat enters view
```

### Light Signaling Math
```
Intensity: I = I_0 x (1 + 2u)
Strobe rate: f = f_0 + 4u
Light radius: r = r_0 x (1 + u)
```

Where `u` = urgency scalar (0-1)

---

## Replay & Ghost System

### Recording
```
Record: globalSeed + fixed-timestep input log
Input entries: Tick, Steer, Throttle, Brake, Handbrake
```

### Playback
```
Second PlayerVehicle entity driven by log (identical sim)
Deterministic via seeded PRNG and pure math
```

### Ghost Rendering
- Semi-transparent, non-colliding
- Optional trail effect
- Different color tint
- Leaderboard validation via server re-simulation

---

## Ghost Racing System

### Race Configuration
- Select difficulty: Personal Best, Easy, Medium, Hard, Expert, World Record
- Multiple ghost opponents (up to 8)
- Real-time position tracking
- Distance to nearest ghost indicator

### During Race
- Current position display
- Gap timing
- Ghost visibility toggle

---

## Spectator Mode

### Camera Modes (7 total)

| Mode | Description |
|------|-------------|
| Follow Target | Standard follow cam on target player |
| Cinematic | Smooth cinematic angles with auto-cuts |
| Overhead | Bird's eye view of track section |
| Trackside | Fixed trackside cameras |
| Free Cam | Free-flying camera with WASD controls |
| First Person | Target vehicle cockpit view |
| Chase | Chase cam behind target |

### Controls
- Next/Previous target
- Camera mode cycling
- Auto-switch toggle (follows action)
- Free cam speed adjustment

### Auto-Switch
- Configurable delay (0 = manual only)
- Follows interesting events (close calls, crashes, overtakes)

---

## Leaderboard System

### Categories

| Type | Description |
|------|-------------|
| High Score | Overall high scores |
| Best Time | Fastest runs to distance |
| Longest Run | Maximum distance achieved |
| Max Speed | Highest speed recorded |
| Total Distance | Cumulative lifetime distance |
| Weekly | Weekly challenge rankings |
| Friends | Friends-only leaderboard |

### Time Filters
- All Time
- Today
- This Week
- This Month
- This Season

### Display
- Paginated view (50 entries per page)
- Local player highlight
- Friend indicators
- Region codes

### Submission
- Automatic on a crash
- Server validation via replay verification
- Anti-cheat via deterministic simulation

---

## Daily Challenges

### Challenge Types
- Distance target
- Score target
- Time survival
- Speed challenge
- No-damage run

### Features
- Daily seed generation
- Unique leaderboard per challenge
- Streak tracking
- Reward multipliers

---

## Performance Stats Display

### Metrics
- FPS (smoothed)
- Frame time: current, shortest and longest since the start (one frame counts at most 333 ms)
- Number of entities, traffic cars, hazards and road segments
- Speed (m/s) and position along the road

FPS and frame times are in game time: in the slow motion after a crash, frames look up to 3.3 times shorter, and the shortest keeps that value.

### Toggle
- SHOW FPS in the display settings

---

## Settings

Changes count from APPLY on; volumes can be heard while the slider moves. BACK and Escape drop them. Key bindings are saved at once.

A click on a drop-down opens its list right below it, in the same style: its text under the text of the drop-down, the check mark of the current choice under the arrow, and the entry under the mouse highlighted like the drop-down itself. UI Toolkit adds the list to the panel, outside the HUD document, so `SettingsUIController.Initialize` attaches the style sheets to the panel as well, and listens there for the choice, which clicks like that of any other setting.

A key's button asks for the new key for 10 s. Escape, Backspace or B on a gamepad cancel. In the first 0.3 s it takes nothing, so a second Enter does not become the new key.

| Tab | Settings |
|-----|----------|
| Controls | Steering sensitivity and deadzone, invert steering, vibration, key bindings (spec 02) |
| Audio | Six volumes, mute in background (spec 07) |
| Display | Quality (spec 06), full screen and V-Sync (not in browsers: the page has a full-screen button for the mouse, phones start in full screen where the browser allows it, and a browser always waits for the screen), FPS, speedometer, damage indicator, HUD scale |
| Gameplay | Speed unit, camera shake and its intensity, motion blur (spec 06), tutorials |

---

## Tutorial Hints

`TutorialGuide` shows one hint at a time in the middle, below the multiplier, naming the controls the player really uses (their key bindings, gamepad, wheel or the buttons on the screen).

| Hint | Learned by |
|------|-----------|
| Change lane | Steering into a lane change |
| Speed up | 1.5 s on the throttle |
| Pass other cars closely | A close pass. Staying in the next lane is not quite close enough (3.5 m, lanes are 3.6 m wide), so the hint advises to steer towards a car alongside: the car goes over as far as it can without touching it |
| Brake (costs half of the risk bonus) | Braking |
| Drift | A handbrake drift. Shown below 130 km/h and taken back at 137: faster, the handbrake can lose the car |
| Siren behind you: hold your lane, it goes around the car by itself | An emergency vehicle that has gone past. Takes precedence while one approaches |

- What a player does without being told counts too, so those who know the game see next to nothing
- A hint stays for 9 s. One that is not followed comes back after the others. Three showings of 3 s or more, in any number of visits, are enough
- Only while the player is driving: no hints over menus, the pause, a crash or the autopilot
- Progress is saved. Once all hints are learned, SHOW TUTORIALS turns itself off; turned on again, it starts over

---

## Warning Indicator System

### Indicators
- Damage warnings (zone-specific)
- Component failure alerts
- Emergency vehicle proximity
- Hazard ahead markers
- Traction: `TRACTION LIMIT` from tyre usage 0.85, `LOSING GRIP` past 1 (clears below 0.75); with tyre squeal, camera shake and a chromatic fringe, so the loss of control the momentum builds toward is readable before it happens

### Presentation
- Edge-of-screen placement
- Urgency-based pulse rate
- Color-coded by type

### Presentation, as built
- On the left, one at a time, the first that applies: `PAUSE QUEUED`, `EMERGENCY VEHICLE` (it is about to arrive, see "Warning and Yielding" in [spec 04](04-traffic-ai.md)), `LOSING GRIP` / `TRACTION LIMIT`, `CRITICAL DAMAGE` (over 80%), and while the risk bonus is over 80% of its cap `HEAVY DAMAGE` (damage over 50%) or else `HIGH RISK`
- At the bottom centre, above the `AUTOPILOT` and `BOOST` boxes, `EMERGENCY APPROACHING` for as long as an emergency vehicle is detected behind (120 m)
- Neither shows behind a menu or after a crash, where nobody can act on it
- White text, 20 px or more at the reference height of 860 and normal HUD size, on an opaque plate with a red frame: warnings have to be read at a glance in front of the lit skyline and the neon road
- The text itself never flashes, only the icons do: the one on the left at 4 Hz, the red and blue arrows at 2 Hz once the vehicle is within 100 m
- Clear of the other displays and the words of the driving hints at every HUD size, from ultra-wide windows down to about square ones; in upright windows the one on the left is drawn over the lower lines of a driving hint
- The one on the left ends at about the horizon. Lower down it would hide cars and wrecks ahead in narrow windows, so its panel is less high at the large size

---

## UI Systems Summary

| System | Function |
|--------|----------|
| ScreenFlowSystem | Screen transitions and state |
| HUDUpdateSystem | Score, speed, damage display |
| MenuNavigationSystem | Title screen, the ways to the main menu and into the game |
| PerformanceStatsSystem | Debug overlay |
| WarningIndicatorSystem | Threat/damage warnings |
