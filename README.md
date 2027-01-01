# Standoff

A 3D duel for phones and computers, written in C# on Godot 4.

Two fighters face each other across a container yard. One has a handgun with three bullets and a few seconds to use them. The other has no gun this turn, only their legs: run, sprint, crouch, crawl, roll, or get behind something. Every gun carries a laser sight, so the one being shot at can see exactly where the gun is pointing and must move before the trigger breaks. Miss three times and the gun changes hands. A hit wins the round. First to three rounds wins.

![Taking the shot](docs/your-shot.png)

| Menu | Armoury | Phone controls |
| --- | --- | --- |
| ![Menu](docs/menu.png) | ![Armoury](docs/armoury.png) | ![Phone](docs/phone.png) |

## What is in it

- **The duel.** Turns, a twelve second clock, three bullets, and a short trigger squeeze before each shot during which the laser brightens. That squeeze is the warning the dodger plays against.
- **Honest ballistics.** A bullet is a moving object, not an instant line. It leaves the barrel at the gun's own speed and takes real time to cross the yard, so a moving target has to be led. The laser shows the exact spot the bullet will strike.
- **Movement that changes what can be hit.** Standing, crouching, crawling and rolling each have their own hit box, so dropping flat under a chest-high shot works.
- **Cover that wears out.** Concrete barriers, crate stacks and sandbags stop bullets, but only one or two each. Someone who hides for the whole round finds their hiding place shot away.
- **A computer opponent at three levels.** When dodging it goes by what a person sees: where the laser is and whether the trigger is being squeezed. When shooting it always knows where you are, even behind cover. It leads moving targets, hunts for a clear line, shoots out cover, and reacts to the squeeze after a human-length delay.
- **Four handguns.** A duty pistol, a compact, a revolver and a competition pistol, modelled part by part, each with a laser sight on the rail. They differ in bullet speed, trigger time and how much they drift in the hand, and each can be tuned three times.
- **Training and armour.** Strength, stamina and focus each have five levels. Body armour gives up to three plates a match, and each plate stops one bullet. Credits come from playing; nothing costs real money. The purchase rules live in one small class, so a shop could be added later without touching the game.
- **Phone controls.** A thumb stick that appears where the thumb lands, drag-to-aim on the right half of the screen, and large buttons for fire, roll, crouch and crawl, kept clear of notches and rounded corners. Every finger is tracked on its own and each touch is acted on as it arrives. A computer gets keyboard and mouse.
- **The deciding shot, again.** When a bullet ends a turn or a round, the last moments are shown once more in slow motion from a camera at the side that travels with the bullet from the muzzle to where it stopped. A caption says what happened in real measurements: where it struck, or by how many centimetres it missed and which part of the body it passed. The replay is played back from a recording of what happened, tick by tick, not from a second run of the duel, so it shows exactly the shot that was fired. The camera is kept out of the containers, the cover and the fighters. Any key, click or tap skips it, and a button on the main menu and the pause menu sets replays to all shots, hits only, or off.
- **Aim speed** is set on the pause screen, from half to double, for the mouse and for a finger alike.
- **Sound** can be turned down or off from the main menu and the pause menu.
- **Progress is kept** between sessions, along with the opponent and the fighter last chosen on the menu, and a damaged or edited save file cannot produce impossible kit. An entry in it that makes no sense is passed over and the rest is kept. A file that cannot be read at all is set aside as `profile.damaged.json`, not written over.

## Running it

You need [Godot 4.8, the .NET edition](https://godotengine.org/download) and the .NET SDK 10 or later. The rules tests on their own need only .NET 8.

Open the folder in Godot and press Play. Or, from a terminal:

```bash
dotnet build
```

```bash
godot --path .
```

To try the phone controls on a computer, with the mouse standing in for a finger:

```bash
godot --path . -- --touch
```

To build for Android or iPhone, use Godot's Project, Export menu. That needs Godot's export templates, plus the Android SDK for Android or Xcode on a Mac for iPhone. The project is already set to landscape and to the mobile renderer on phones.

## Controls

| | Computer | Phone | Gamepad |
| --- | --- | --- | --- |
| Move | W A S D or the arrow keys | Left thumb stick | Left stick |
| Sprint | Shift | Push the stick to its rim | Left trigger |
| Roll | Space | ROLL | A |
| Crouch | C | CROUCH | B |
| Crawl | X or Z | CRAWL | X |
| Aim | Mouse | Drag on the right half | Right stick |
| Fire | Click | FIRE | Right trigger |
| Pause, and play on | Esc | Pause button, or Back on Android | Start |
| Back to the menu from the armoury or a result | Esc | Back, or Back to the menu | Start, or B |
| Start, or play again | Enter | Start the duel, Play again | Play again, with A |
| Work the menus | Mouse, or Tab and the arrow keys with Enter | Tap | Stick or cross, with A |

The keys go by where they are and not by their letters, so on a French keyboard moving is Z Q S D. The hints on the screen show the letters your keyboard has.

The gamepad's buttons are named as on an Xbox pad. On others they are the ones in the same places.

## How it is put together

| Folder | What is there |
| --- | --- |
| `rules/` | The rules of the duel and of upgrades, in plain C# with no engine in them |
| `tests/` | Tests for those rules, with no packages to download |
| `scripts/Game.cs` | The loop: orders in, bullets and lasers moved, camera placed |
| `scripts/Fighter.cs` | One duellist: body, animation, movement, hit box, armour |
| `scripts/Bot.cs` | The computer opponent |
| `scripts/Armoury.cs` | The handguns, built from parts |
| `scripts/Arena.cs` | The yard, the light and the breakable cover |
| `rules/Replay.cs` | The recording of a duel, how close a shot came, and the replay's timeline and camera path |
| `scripts/Replay.cs` | Showing a recorded shot again in the yard |
| `scripts/Touch.cs` | Phone controls |
| `scripts/Hud.cs` | Scoreboard, menus and the armoury screen |
| `scripts/Sfx.cs` | Every sound, generated in code, so there are no audio files |
| `scripts/Trailer.cs` | The directed sequence behind `--trailer`: scenes, cameras and cuts |
| `scripts/Promo.cs` | Title graphics for the trailer, drawn in code |
| `scripts/Score.cs` | The trailer's soundtrack, generated from arithmetic |
| `shaders/` | Clothing, ground, and the steel, concrete, timber and sacking surfaces |

The fighters arrive unclothed from the model pack. A shader dresses them, using a map of body regions worked out from the skeleton when the game starts.

## Checks

```bash
dotnet run --project tests
```

runs the rules tests. And

```bash
godot --headless --path . -- --sim
```

plays a whole match, computer against computer, at eight times speed with nothing drawn, and prints the result. It is a quick way to see that a full match still runs from the first countdown to the last hit. Add `--level=0`, `--level=1` or `--level=2` to choose how good the two computer players are, from Rookie to Deadeye; without it they are Marksmen. Both carry what the opponent carries at that level, whatever is in the save file.

The match begins by printing `SEED` and a number. Every choice the two computer players make follows from it, so

```bash
godot --headless --path . -- --sim --seed=2606627627
```

plays that same match again, line for line, on the same machine and build. It is how a match that went wrong is looked at a second time.

## Limits

- It has been run on a Mac. The phone layout and touch handling were tried there with the mouse standing in for a finger, not yet on an Android phone or an iPhone.
- The gamepad was tried with presses made by a script, not yet with a pad in the hand, and the key names have not been seen on a keyboard of another layout.
- The replay has been checked by tests of its recording, measurements, timeline and camera path, and by whole matches run with nothing drawn; how it looks on screen has had less time than the rest.
- One yard, two fighters, one opponent at a time, no online play.
- The free animation pack has no crawl, so crawling uses its swimming motion laid along the ground.

## Credits

Characters and animations are by Quaternius (CC0). See [CREDITS.md](CREDITS.md). The code is under the [MIT licence](LICENSE).

## Phone builds

`export_presets.cfg` holds an Android and an iPhone preset. Both need Godot's 4.8 .NET export templates.

- **Android:** with Java 17 and the Android SDK (build tools 36.1.0) set in Godot's editor settings,
  `godot --headless --export-debug Android build/android/Standoff.apk` produces a signed arm64 APK.
- **iPhone:** `godot --headless --export-debug iOS build/ios/Standoff.xcodeproj` writes an Xcode project
  (set your Apple team ID in the preset first). It builds for a real iPhone. Godot's .NET templates do not
  include an Apple-silicon simulator build, so it cannot run in the iOS Simulator on an M-series Mac.

## Trailer

The game can film itself. `--trailer` runs a four-minute directed sequence: live matches between two computer
players, staged scenes for each move, scripted cameras that cut on the beat, title graphics drawn in code
(`scripts/Promo.cs`) and a soundtrack generated from arithmetic (`scripts/Score.cs`).

    godot --write-movie trailer.avi --fixed-fps 60 -- --trailer

`--from=` and `--until=` (seconds) render part of it. Keep the window uncovered while it records: macOS stops
drawing a hidden window.
