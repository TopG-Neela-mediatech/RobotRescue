# Robot Rescue - Audio Script

Kids game, ages 4-6. The sheet next to this file (`Robot Rescue - Audio Script.xlsx`) is the recording list.
Its columns are the same as every Playschool game: `voiceover_text`, `emotion`, `activity_name`, `voiceover_title`.

- **`voiceover_title` is the key.** `RuntimeAudioLoader` finds each clip by that exact string, so the clip names must match the sheet.
- **`activity_name`** is `robotrescue` for every row.
- **No line says a level number.**
- Every key in `SoundManager.audioMapper` has a row, and every row has a key (44 lines).

---

## 1. How the audio is wired (same structure as BuildABot / Ambulance Emergency / Sonu's Little Butterfly)

Scene hierarchy (`Assets/Scenes/RobotRescue.unity`):

```
Others
  Main Camera
  Global Light 2D
  EventSystem
MainCanvas                 Canvas + CanvasScaler (1920x1080, match height) + TabSwitcher
  BGPanel/Background
  LevelMain/PlayArea       2208x1080 design; TabSwitcher widens it on wider screens and scales it down on narrower ones
    BeltStation            anchored bottom-left
      Machine (x1.35)      Conveyor (belt / tray, chevrons, warning lights, ItemsLayer), Shutter (door, posts,
                           indicator light + gauge), Crane (DragArea, Rail, Carriage/Cable + Magnet)
    TruckStation           anchored bottom-right: Vehicle/Body (VehicleRig: wheels, PartSlots = the repair list as grey
                           cut-outs, the next one glows on ordered levels; robot seat), RobotLedge, LowerButton
    FlyLayer, TutorialHand
  FxLayer                  pooled UI particles (UiFx): sparks, stars, puffs, trails, confetti
  HUD                      SafeAreaFitter: PlayschoolBackButton, TimerPill, LivesPill (NewUI icons; no hint button, the idle tutorial is the help)
StoryCanvas_Root           opening story (first launch only)
Scripts
  GameManager              GameManager.Instance.SoundManager points at the SoundManager below
  LevelManager
  RescueMissionController
  CraneController
  ConveyorController
  ShutterController
  RepairManager
  RescueSequence
  LivesController
  TutorialController
  HUDController
  EndPanel
  SoundManager             SoundManager.cs (tmkoc.robotrescue)
    BGMSource              AudioSource: loop on, play on awake off (background music)
    SFXSource              AudioSource: loop off, play on awake off (one-shot sound effects)
```

`SoundManager` has three parts:

| Part | What it is |
|---|---|
| `audioMapper` (`AudioMapper`) | Every voice key, grouped by when it plays. The defaults in code match the sheet. |
| `bgmSource` / `sfxSource` | The two AudioSources above. |
| `sfxData` (`SfxType` + clip + volume) | The sound-effect clips, set in the Inspector. A type can have several clips; one is picked at random, never the same twice in a row. |

- **Voice lines** play through `RuntimeAudioLoader.Instance.PlayRuntimeAudio(key)`. A new line stops the one before it. Every voice method returns the clip length (or -1 if the key is missing) and the game carries on silently.
- **Low-priority lines** (`emptypickup*`, `reverse*`, `idle*`) are skipped if another line is already playing, so they never cut a repair or intro line.
- **Throttled lines:** `nostick*` and `emptypickup*` play on the 1st event, then every 2nd, never within 6 s. `spare*` every 3rd, 8 s. `notyet_*` at most every 4 s. `shutterclosed*` every 2nd, 6 s. `reverse*` every 3rd reversal, 15 s. The SFX plays every time.
- **Story slides** use the returned length to time each slide (minimum 3 s).

---

## 2. When each voice line plays

| Key(s) | Plays when | Called from |
|---|---|---|
| `slide1`-`slide4` | Opening story, first launch only, one per slide: robot on the ledge, Iyer and the broken vehicle, the mixed-up workshop, the magnet crane | `StoryController` -> `SoundManager.PlayIntroSlide(i)` |
| `levelintro1`-`levelintro5` | Start of each level (indexed by level, merged story beat + objective). (Was also replayed by the hint button, which is now removed.) | `RescueMissionController.IntroRoutine` -> `PlayLevelIntro(index)`; `HUDController` -> `PlayCurrentPrompt` |
| `firststick` | The first steel object the magnet lifts in a level | `CraneController` -> `PlayFirstStick()` |
| `nostick1`-`nostick3` | Magnet touches wood or plastic and rises empty (random, throttled) | `CraneController` -> `PlayNoStick()` |
| `emptypickup1`, `emptypickup2` | Magnet comes down where there is nothing (random, throttled) | `CraneController` -> `PlayEmptyPickup()` |
| `spare1`, `spare2` | A steel part that is not needed (washer, or an already-fitted kind) goes back to its place on the belt (throttled) | `CraneController.ResolveLifted` -> `RepairManager.PlaySpare` -> `PlaySpare()` |
| `fitted_axle`, `fitted_gear`, `fitted_bracket`, `fitted_bolt` | That part flies into the vehicle and its mechanism moves (wheels spin / winch turns / arm mount / arm locks) | `RepairManager.FitPart` -> `PlayFitted(part)` |
| `notyet_axle`, `notyet_bracket`, `notyet_gear`, `notyet_bolt` | Levels 3-5: a repair part was lifted too early; it drops back on the belt and the current slot pulses. Key is the part needed *now* | `RepairManager.PlayTooEarly` -> `PlayNotYet(current)` |
| `current_axle`, `current_bracket`, `current_gear`, `current_bolt` | Levels 3-5: naming the part needed now. Only the hint button played these; it is removed, so they are currently unused (keep the recordings for a future hint) | `HUDController` -> `PlayCurrentPrompt` |
| `shutterclosed1`, `shutterclosed2` | Levels 4-5: the closed shutter stops the magnet | `CraneController` -> `PlayShutterClosed()` |
| `reverse1`, `reverse2` | Level 5: amber light starts flashing before the belt reverses | `ConveyorController.ReverseRoutine` -> `PlayReverseWarning()` |
| `leadhint` | Moving belt: after 2 empty pickups in a row, with the hand showing where to wait ahead of the part | `TutorialController.ShowLeadHint` -> `PlayLeadHint()` |
| `idle1`-`idle3` | No input for 10 s: the hand demonstrates drag + Lower | `TutorialController` -> `PlayIdle()` |
| `rescue1`-`rescue3` | All repairs done: the robot jumps down from its shelf onto the parked truck | `RescueSequence.Play` -> `PlayRescue()` |
| `levelout1`-`levelout3` | The robot is safe on the truck roof, after the rescue line has finished, before the Playschool win pop-up | `RescueSequence.Play` -> `PlayLevelOutro()` |
| `finaloutro` | After the final mission's rescue celebration (confetti), instead of a level outro | `RescueSequence.Play(finalMission)` -> `PlayFinalOutro()` |

**Shared Playschool lines (not in this sheet):** when the level timer runs out `RuntimeAudioLoader.PlaytimesupAudioClip()` plays, and when the last life is lost `PlayRetryAudioClip()` plays (`SoundManager.PlayTimeUp()` / `PlayRetry()`), before the Playschool retry pop-up. Timer and lives are off on the first (tutorial) level.

**Lengths:** keep `firststick`, `nostick*`, `emptypickup*`, `notyet_*`, `shutterclosed*` and `idle*` under 2 s (they follow quick actions). `fitted_*` under 3 s (the next attempt can start right after). Story, intro, rescue and final lines can be longer.

---

## 3. Clip names (copy-paste)

```
slide1
slide2
slide3
slide4
levelintro1
levelintro2
levelintro3
levelintro4
levelintro5
firststick
nostick1
nostick2
nostick3
emptypickup1
emptypickup2
spare1
spare2
fitted_axle
fitted_gear
fitted_bracket
fitted_bolt
notyet_axle
notyet_bracket
notyet_gear
notyet_bolt
current_axle
current_bracket
current_gear
current_bolt
shutterclosed1
shutterclosed2
reverse1
reverse2
leadhint
idle1
idle2
idle3
rescue1
rescue2
rescue3
levelout1
levelout2
levelout3
finaloutro
```

---

## 4. Music and SFX (local clips, not voice)

Temporary clips are in `Assets/ImportedAssets/00Sounds/` (copied from AnimalClaw / AmbulanceEmergency). Replace them with the suggested files.

| Use | Where | Temp clip | Suggested file |
|---|---|---|---|
| Background music, loop | `BGMSource` | `BGM.mp3` | `robotrescue_bgm_workshop.mp3` (light, playful workshop loop) |

| `SfxType` | Plays when | Temp clip | Suggested file |
|---|---|---|---|
| `Click` | UI taps | `Click.mp3` | `sfx_ui_click.wav` |
| `ButtonPress` | Green LOWER push button pressed (clunk + machine whir) | `ButtonPress.wav` | `sfx_button_press.wav` |
| `MagnetDown` | Lower pressed, magnet starts down | `Click.mp3` | `sfx_magnet_whir.wav` |
| `MetalClick` | Steel snaps up to the magnet | `Click.mp3` | `sfx_magnet_clink.wav` |
| `Thud` | Magnet touches wood / plastic | `Incorrect.mp3` | `sfx_soft_thud.wav` |
| `Correct` | Required part collected | `Correct.mp3` | `sfx_correct_chime.wav` |
| `Wrong` | Part collected too early | `Incorrect.mp3` | `sfx_wrong_boop.wav` |
| `Clang` | Shutter closes / blocks the magnet | `Incorrect.mp3` | `sfx_shutter_clang.wav` |
| `Spare` | Spare part goes back to the belt | `Click.mp3` | `sfx_spare_boop.wav` |
| `Warning` | Belt reversal warning starts | `Incorrect.mp3` | `sfx_warning_beep.wav` |
| `Engine` | Robot lands on the truck, wheels turn | `Siren.mp3` | `sfx_rescue_vehicle_go.wav` |
| `Cheer` | Robot lands on the truck (rescue celebration) | `Correct.mp3` | `sfx_kids_cheer.wav` |
| `Repair` | Part fits into the vehicle (ratchet) | `Correct.mp3` | `sfx_repair_ratchet.wav` |
