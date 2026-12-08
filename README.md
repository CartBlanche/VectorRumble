# Vector Rumble

Fast, glowing arena combat for one to four pilots, drawn entirely in lines. Pick a ship, pick an arena, and out-fly your friends (or up to three AI pilots) until one ship is left flying.

Vector Rumble began as the XNA *VectorRumble* sample. Version 2.0 is a remaster of the MonoGame port: new menus, AI pilots, network play and your own ships and arenas.

**Play it:** [softsavage.itch.io/vector-rumble](https://softsavage.itch.io/vector-rumble) (Windows, macOS, Linux and Android).

## What's in it

* **Five ships** (Blaster, Destroyer, Defender, Nimble, Bat-ter Up) that differ in size, mass and thrusters, and **four arenas** plus a random pick.
* **AI pilots**: zero to three, at Easy, Medium or Hard, so a match works with nobody else in the room.
* **Network play** over a local network, with a lobby. Windows, macOS, Linux and Android play together. Players who leave stay on the final scoreboard, greyed out.
* **Hop** over other ships (they pass under you), with a shadow to show the height.
* **Power-ups**: Double Laser, Triple Laser and Rockets, plus mines.
* **Make your own**: a [browser editor](Editor/README.md) for arenas and ships. Drop the files into the game's `Arenas` and `Ships` folders and they appear in the pickers, and are sent to the other players in a network match.
* **Match rules**: first to 5 to 25 kills, 0 to 10 asteroids, and free aim for gamepads and touch. The game remembers your last ship, colour and rules.
* **Look and sound**: glowing vector lines with bloom, shockwave rings, a sky behind the arena (stars, constellations, planets, nebulae, a comet) with its layers switchable in Settings, and sounds that pan left and right with where they happen.
* **Seven languages**: English, German, Spanish, French, Japanese, Korean and Simplified Chinese.
* **Platforms**: Windows (x64, ARM64), macOS (Apple silicon and Intel), Linux (x64, ARM64) and Android.
  An iOS project is included in `iOS/` (landscape, iOS 15 and later). It builds and runs in the simulator but has not been released.

## Controls

| | Keyboard (WASD) | Keyboard (arrows) | Gamepad | Touch |
|---|---|---|---|---|
| Turn and thrust | A, D, W | Left, Right, Up | Left stick | Left stick |
| Fire ahead | Tab | Right Ctrl or Right Alt | Right shoulder | Fire button |
| Fire any direction (Free Aim) | | | Right stick | Right stick |
| Drop a mine | S | Down | B | B |
| Hop | Space | Right Shift | A | A |
| Pause | Escape | Escape | Start | Start |

In a network game one player uses the whole keyboard (either layout).

## Your own ships and arenas

Files are looked for in `Vector Rumble/Arenas` and `Vector Rumble/Ships` inside your application data folder (`~/Library/Application Support` on macOS, `%LOCALAPPDATA%` on Windows, `~/.local/share` on Linux, the Documents area on Android). Open the [editor](Editor/README.md), export a file and drop it in.

## Building from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download). The reusable parts of the game (screens and menus, input, rendering, audio, settings, world simulation and LAN networking) live in [VectorEngine](https://github.com/CartBlanche/VectorEngine), shared with [Solid Ops](https://github.com/CartBlanche/SolidOps). Clone it **next to** this repository (`CartBlanche/VectorEngine` beside `CartBlanche/VectorRumble`), or pass `-p:EngineDir=/path/to/VectorEngine/`.

```bash
dotnet build Desktop -c Release     # build the desktop game
dotnet test                         # unit tests
dotnet run --project Desktop
```

The shaders are compiled by the MonoGame content pipeline, which needs Wine on macOS and Linux.

### Release builds

`scripts/build-macos-desktop-android.sh` builds everything for a release on a Mac, into `artifacts/`: Windows and Linux archives, a signed and notarised macOS installer, an itch zip of the stapled app, and a signed Android APK and AAB. See the header of the script and `scripts/package-macos-pkg.sh` for what it needs (Developer ID certificates, a `notarytool` profile, an Android keystore).

```bash
scripts/build-macos-desktop-android.sh --notarize
```

The game's scripted screenshot harness is `Core/DevShots.cs`, compiled only with `-p:DevShots=true`.

## Credits

* Code and design: Dean Ellis, Dominique Louis
* With thanks to: Christian Thode, Yuan-Zzzz
* Built with [MonoGame](https://monogame.net) and [VectorEngine](https://github.com/CartBlanche/VectorEngine)
* Font: [GNU Unifont](https://unifoundry.com/unifont/) glyphs, and Orbitron (both under the SIL Open Font License; the licences ship with the game)

## Contributing

Pull requests are welcome. If you find a bug or want a feature, use the [issue tracker](https://github.com/CartBlanche/VectorRumble/issues), and search it first. Better translations are very welcome too: the strings are in `Core/Strings.<language>.resx`.

## License

The Vector Rumble project is under the [Microsoft Public License](https://opensource.org/licenses/MS-PL) except for a few portions of the code. See [LICENSE.txt](LICENSE.txt) for details. Third-party libraries are under their own licenses.
