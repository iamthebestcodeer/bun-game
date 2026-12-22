# Run Bun Bun Run

A two-lane arcade climber: hop up a collapsing shaft, dodge what lives in it, and stay ahead of the lava. Made with C#, raylib and .NET 11 Native AOT. [Download the latest release](https://github.com/iamthebestcodeer/bun-game/releases/latest). The desktop builds include the .NET runtime.

| Platform | How to run |
| --- | --- |
| Windows x64 | Run [BunRun-win-x64-Setup.exe](https://github.com/iamthebestcodeer/bun-game/releases/latest/download/BunRun-win-x64-Setup.exe) and launch the game from the Start menu. The installer is unsigned. |
| Debian 12+ / Ubuntu 22.04+ x64 | Download [BunRun-linux-x64.deb](https://github.com/iamthebestcodeer/bun-game/releases/latest/download/BunRun-linux-x64.deb), run `sudo apt install ./BunRun-linux-x64.deb`, then launch from the apps menu or run `/usr/games/bunrun`. |
| WebAssembly | Extract the [browser ZIP](https://github.com/iamthebestcodeer/bun-game/releases/latest/download/BunRun-browser-wasm.zip) and serve the whole folder on a static HTTP or HTTPS host. For local play run `python3 -m http.server 8080` there and open http://localhost:8080. Opening the HTML directly will not work. |

The release also has `BunRun-crazygames.zip`, the same browser build with the CrazyGames SDK for cloud saves, their mute setting and ad breaks between climbs. It is made by `packaging/crazygames.sh` for uploading to their developer portal.

Remove the game from Windows Installed Apps or use `sudo apt remove bunrun` on Linux. Uninstalling keeps your local saves.

## Play

Each press is one jump to the next floor, on the side you choose. Ledges crack and crumble under you, so keep moving. They grow back a moment later.

If you miss or get knocked off, quickly press the side with a ledge to clutch: the rabbit grabs the one it just slipped past. You get one try per fall, and pressing the wrong side wastes it.

| Input | Action |
| --- | --- |
| A / Left, D / Right, or tap a side | Jump to that side |
| W / Up / Space | Jump straight up |
| S / Down | Drop through the ledge |
| P / Esc | Pause or resume |
| R | Start over from the pause or results screen |
| M / B | Mute / next song |
| F11 | Fullscreen |

Gamepads work too: stick, D-pad or shoulder buttons to jump, Start to pause.

The shaft has six areas, each with its own ledges, monsters and music: Mossy Hollow, Ghostlight Caverns (floor 40), Glowcap Grotto (90), Frostfang Pass (150), Ember Forge (220) and the open sky at floor 300, which goes on forever. Gulp, a serpent, hunts you through some stretches.

- **Flow:** jump again soon after landing to build a chain. Chains of 10, 25 and 50 floors make carrots worth 2, 3 and 4.
- **Power-ups:** the bubble blocks one hit, even lava. The rocket smashes upward, freeze stops the lava and the magnet pulls in carrots.
- **Burrow:** spend carrots on new rabbits and better power-ups.
- **Daily climb:** one tower a day, the same for everyone, without upgrades. Each day of the week has its own map, with a new layout every time it comes back. Days change at midnight UTC.

| Day | Map | What's different |
| --- | --- | --- |
| Monday | Mushroom Madness | Mushrooms everywhere, and falls are slow and floaty |
| Tuesday | Ghost Shift | Lights out: you only see what's near you |
| Wednesday | Cold Snap | Slippery ice slides you towards the gap |
| Thursday | Frying Pan | The lava comes in waves, with a rest after each |
| Friday | Snake Pit | Gulp never quits, and every bite you dodge pays carrots |
| Saturday | Wrong Way Up | The areas in reverse, hardest at the bottom |
| Sunday | Carrot Rush | Carrots everywhere, and each one pushes the lava back |

- **Feats:** 15 goals that pay out carrots.
- **Graphics:** if the game runs slowly, set Graphics to Medium or Low in Settings. Low draws the tower at two thirds of the resolution and turns off the lighting.

## Saves

Progress and unfinished climbs save on pause, when you quit and when a browser tab is hidden. Choose Continue on the title screen to pick up where you left off.

- Linux: `$XDG_DATA_HOME/BunRun/save-v2.json` (normally `~/.local/share/BunRun/save-v2.json`)
- Windows: `%LOCALAPPDATA%\BunRun\save-v2.json`
- Browsers: local storage under `bunrun.save.v2`. Clearing site data clears progress.

The first launch reads your best score and settings from a version 1 save and leaves that file alone. An unfinished version 1 climb can't be continued because the tower has changed. Saves stay on each device.

## Build and test

Use the .NET 11 SDK. On Linux install Clang and the Native AOT prerequisites.

```sh
dotnet publish -c Release -r linux-x64 -o dist/BunRun
./dist/BunRun/BunRun --test
./dist/BunRun/BunRun
```

For Windows use a Windows machine with the Visual Studio C++ desktop workload and run `dotnet publish -c Release -r win-x64 -o dist/BunRun`. For WebAssembly install `dotnet workload install wasm-tools`, then run `dotnet publish Web/BunRun.Web.csproj -c Release -o dist/web`. The static site is in `dist/web/wwwroot`.

Pushing a version tag such as `v1.0.0` runs the release workflow. It installs, tests and removes the Debian and Windows packages on clean runners, packages the WebAssembly site, and publishes the three downloads and a SHA-256 checksum file. A manual workflow run on a branch only builds the artifacts.

The rules run at a fixed 120 Hz, independent of drawing speed.

### Developer options

| Command | What it does |
| --- | --- |
| `BunRun --test` | Checks the rules, saves and climbability without a window |
| `BunRun --tune` | Plays simulated climbs at five skill levels and prints how far each gets |
| `BunRun --soak 6000` | A bot plays the whole game, menus included, for that many frames. Nothing is saved |
| `BunRun --shot out --at 90` | Saves screenshots from floor 90 and prints frame times and garbage. Add `--detail 0`, `1` or `2` for Low, Medium or High graphics `--map 1` to `7` for a daily map and `--uncapped` for real speeds |
| `BunRun --bake assets` | Redraws the letter sheet, `gfx/type.png` and `gfx/type.txt`, from the two fonts in the assets folder. Run it after changing a font or adding a character |

The art, sounds and three of the songs are generated by code. `python3 tools/art.py` draws every image (pycairo, NumPy, SciPy, Pillow), `tools/icon.py` makes the app icon, `tools/sfx.py` makes the sounds (NumPy, SciPy, FFmpeg) and `tools/music.py` renders the songs (FluidSynth).

## Credits

All artwork and sound effects are original to this project. The music was arranged for it and rendered with FluidSynth and TimGM6mb. The idea came from a short AI-generated clip of a game that didn't exist.

Lilita One and Outfit are included under the SIL Open Font License in assets/OFL.txt. Raylib and Raylib-cs use the zlib license.
