# sango2-claude — 三国群英传2 for iPhone (Unity port)

A from-scratch Unity 6 re-implementation of 三国群英传2 (Heroes of the Three Kingdoms 2, 1.05+ edition).
It plays in landscape and fits any screen: the game keeps the original 480-pixel height and widens
to the phone's aspect ratio inside the safe area (notch/Dynamic Island aware).

**No game data is included.** The app reads your own copy of the game's files at runtime.

## Playing on iPhone

1. Download `sango2-unsigned-ipa` from the latest successful
   [Actions run](../../actions/workflows/build-ios.yml) and sideload it
   (AltStore, SideStore, Sideloadly, TrollStore, …).
2. Open the app once, then in the **Files** app go to *On My iPhone → 三国群英传2* and copy in:
   - `Sango2.PAK` (required)
   - the `MP3` folder (music, optional)
   - a `Shape` folder (face packs and other loose-file patches, optional)
3. Return to the app; it picks the files up automatically.

Touch controls: tap = left click, long-press or two-finger tap = right click, drag = scroll.

## How it works

| Layer | Where | Notes |
|---|---|---|
| PAK archive | `Assets/Scripts/Data/PakArchive.cs` | `PAKS` header, 64-byte directory entries, files stored raw; loose files override |
| Sprites | `Shp.cs` | `TLHS` RLE rows of RGB565, blitted directly into a 16-bit framebuffer |
| Fonts | `Big5Font.cs` | The game's own 1bpp bitmap fonts, addressed by Big5 codes |
| INI data | `IniDoc.cs` | Big5 text, duplicate sections (scenarios, generals, magic, items) |
| Display | `Platform/GameDisplay.cs` | RGB565 framebuffer → one texture upload per frame → sharp-bilinear upscale |
| Input | `Platform/Pointer.cs` | Touch → mouse semantics of the original |

## Building

- **CI** (`.github/workflows/build-ios.yml`): Linux exports the Xcode project (one Unity activation per run);
  macOS only runs `xcodebuild` and zips the unsigned IPA.
  Needs the repository secrets `UNITY_LICENSE`, `UNITY_EMAIL`, `UNITY_PASSWORD`.
- **Local test build** (Windows): `Unity -batchmode -quit -projectPath . -buildTarget Win64 -executeMethod Sango2Build.BuildWindows`,
  then run `Builds/Windows/Sango2.exe` with `SANGO2_DIR` pointing at the game folder.
- **Tests**: `Unity -batchmode -projectPath . -runTests -testPlatform EditMode`. The real-data tests run
  when the game folder is found (next to the project, or via `SANGO2_DIR`) and are skipped otherwise.

## Status

- [x] Data layer: PAK, SHP, fonts, INI, TGA/TEX, WAV, MP3 music
- [x] Auto-fit landscape display, touch input, on-device data import
- [x] CI: unsigned IPA
- [ ] Title menu, scenario select
- [ ] Strategy map, domestic commands, AI
- [ ] Battles, magic scripts
- [ ] Save/load
