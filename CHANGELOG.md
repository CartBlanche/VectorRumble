# Changelog

## 2.0.0 (December 2026)

A remaster of the MonoGame port of VectorRumble.

### New
- AI pilots: zero to three in single player, at Easy, Medium or Hard.
- Network play over a local network, with a lobby, a host's choice of rules, sky and arena, and a scoreboard that keeps players who leave (greyed out, marked "Left") and tells everyone when somebody does.
- Windows, macOS, Linux and Android can play together in one match.
- Your own ships and arenas: a browser editor, and folders the game reads. Files you do not have are sent to you by the host.
- Hop over other ships, with a shadow showing your height.
- Shockwave rings on explosions, mines and hop landings.
- A sky behind the arena (constellations, planets, nebulae, a comet) chosen by the host so every machine shows the same one; layers can be switched off in Settings.
- Directional sound: sounds pan left and right with where they happen (Settings can turn it off).
- Ships and asteroids drawn 1.5 times larger, with thrusters and flames that lean into turns; ships collide by their own radius.
- New power-up icons, and a Single Player preview of your ship against its AI rivals.
- New menus in a neon frame style, with a loading bar, sliders you can click, tap and drag, and menus that pause after ten seconds without input.
- Match rules: first to 5 to 25 kills, 0 to 10 asteroids, free aim. The game remembers your last ship, colour and rules.
- Android build with touch controls, an adaptive icon and a themed (monochrome) icon.
- Seven languages: English, German, Spanish, French, Japanese, Korean and Simplified Chinese.
- Player names in each ship's colour across the top of a match.
- Screenshots with F12 (or Print Screen) on desktop.
- Windows ARM64 and Linux ARM64 builds; a signed and notarised macOS installer.

### Changed
- Settings gain AI difficulty, Sky and Directional sound, and remember more of your choices.
- Windows builds open without a console window.
- Rematch starts a fresh match for the same pilots.

### Fixed
- The winner could be named wrongly after a player had left a network match.
- Rematch used to end at once, because the old scores were kept.
- The About screen's links did not open on desktop.
- Android: the hop crashed, because sounds could not be loaded from the app.
