# Run Bun Bun Run

A portrait arcade climber made with C#, raylib-cs and .NET 10 Native AOT. [Download the latest release](https://github.com/iamthebestcodeer/bun-game/releases/latest). The desktop builds include the .NET runtime.

| Platform | How to run |
| --- | --- |
| Windows x64 | Run [BunRun-win-x64-Setup.exe](https://github.com/iamthebestcodeer/bun-game/releases/latest/download/BunRun-win-x64-Setup.exe) and launch the game from the Start menu. The installer is unsigned. |
| Debian 12+ / Ubuntu 22.04+ x64 | Download [BunRun-linux-x64.deb](https://github.com/iamthebestcodeer/bun-game/releases/latest/download/BunRun-linux-x64.deb), run `sudo apt install ./BunRun-linux-x64.deb`, then launch from the apps menu or run `/usr/games/bunrun`. |
| WebAssembly | Extract the [browser ZIP](https://github.com/iamthebestcodeer/bun-game/releases/latest/download/BunRun-browser-wasm.zip) and serve the whole folder on a static HTTP or HTTPS host. For local play run `python3 -m http.server 8080` there and open http://localhost:8080. Opening the HTML directly will not work. |

Remove the game from Windows Installed Apps or use `sudo apt remove bunrun` on Linux. Uninstalling keeps your local saves.

## Play

Press Space or Enter, or click the play button. Each press makes one jump. The first two ledges are on the left. The lava starts rising after your first successful climb. Cracks spread across each ledge when you land. Watch for falling chips, glowing fractures and a shake just before it crumbles. Ledges last 1.5 seconds at first and 0.35 seconds from floor 106 onward. Lava climbs faster and enemies patrol more often as you climb. Jump before it vanishes. The starting floor stays solid.

| Input | Action |
| --- | --- |
| A / Left or D / Right | Jump to the next level on that side |
| Click the left or right half | Jump to that side |
| W / Up / Space | Jump straight up |
| S / Down | Drop through the current ledge |
| P / Esc | Pause or resume |
| M | Toggle audio |
| B | Cycle soundtracks |
| Space / Enter / R | Start or replay from the menu |

Pass moving bats and ghosts when they are on the other side. A hit knocks you down. A missed jump can land on a lower ledge. Each new floor earns two points, and climbing back up to a previous ledge earns no extra points.

## Saves

Pausing, closing the desktop window, or leaving the browser tab saves your unfinished climb, best score and audio preferences. A saved climb opens paused. Press Space or tap to resume, or press R while paused for a fresh start. Falling into lava clears the unfinished run. The next levels beyond the saved section are randomly generated.

- Linux uses `$XDG_DATA_HOME/BunRun/save-v1.json` (normally `~/.local/share/BunRun/save-v1.json`).
- Windows uses `%LOCALAPPDATA%\BunRun\save-v1.json`.
- Browsers use local storage under `bunrun.save.v1` for the current site. Clearing site data also clears progress. Allow storage and use the same browser profile, host and port to keep your save.

Desktop builds read the older `settings` file on first launch. Saves stay local and are separate on each device.

Auto starts with Boardwalk and crossfades into Overdrive over three seconds starting at floor 32. Falling back does not reverse the music. A new run returns to Boardwalk.

Press B at any time or click the song name on the title or results screen. The game saves your choice. Stampede uses swinging brass and clarinet, Boardwalk uses steel drums and guitar, and Overdrive uses fast synths and rock drums. Original restores the first synth soundtrack. Each track has a matching ghost-cave arrangement. Pause freezes playback. M toggles music and effects together.

The three new scores were rendered offline using FluidSynth and TimGM6mb. Auto streams one Ogg file during steady play and two during crossfades.

## Build and test

Use the .NET 10 SDK. On Linux install Clang and the Native AOT prerequisites.

```sh
dotnet publish -c Release -r linux-x64 -o dist/BunRun
./dist/BunRun/BunRun --test
./dist/BunRun/BunRun
```

For Windows use a Windows machine with the Visual Studio C++ desktop workload and run `dotnet publish -c Release -r win-x64 -o dist/BunRun`. For WebAssembly install `dotnet workload install wasm-tools`, then run `dotnet publish -c Release -r browser-wasm`. The static site is in `bin/Release/net10.0/browser-wasm/AppBundle`.

Pushing a version tag such as `v1.0.0` runs the release workflow. It installs, tests and removes the Debian and Windows packages on clean runners, packages the WebAssembly site, and publishes the three downloads and a SHA-256 checksum file. A manual workflow run on a branch only builds the artifacts.

The test runs a deterministic simulation without opening a window. The game uses a fixed 120 Hz simulation independent of drawing speed.

## Reference

The menu illustrations, cave textures, platforms and several sounds were adapted from the supplied sora.mp4. The character sprites, movement, effects and jump sound were recreated for this project. The footage leaves the exact rules unspecified. The opening uses a fixed sequence, then the game generates more floors indefinitely. Check rights to the supplied material before redistributing it.

Outfit is included under the SIL Open Font License in assets/OFL.txt. Raylib and Raylib-cs use the zlib license.
