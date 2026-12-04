# Spawntrap

A Roblox launcher for Windows. You open Roblox through Spawntrap instead of the normal launcher. It keeps Roblox up to date, and adds settings for performance, how the game looks, and running more than one Roblox at a time.

## Download

1. Download the `Spawntrap-v….exe` file from the [Releases page](https://github.com/Spawnorix/SpawnTrap/releases/latest).
2. Run it and follow the installer.
3. From then on, joining a game on the Roblox website opens it through Spawntrap.

You need Windows 10 or 11 and the [.NET 6 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/6.0). If you don't have it, Windows will offer to download it the first time you run Spawntrap.

Windows may show an "unrecognized app" warning, because the app isn't signed. Click **More info**, then **Run anyway**.

Spawntrap updates itself when a new version comes out.

## Features

**Performance**
- Graphics presets (Potato, Balanced, Max) in one click
- FPS cap
- Optional Windows and NVIDIA tweaks for Roblox, like higher process priority

**Multiple Roblox windows**
- Run more than one Roblox at the same time
- Arrange the windows in a grid automatically

**World** (how the game looks)
- Custom skyboxes, including animated skies
- Dark and realistic texture packs
- Extra effects: shinier surfaces, better water, softer shadows, glow

**Games**
- Save different settings for different games. They switch automatically when you join that game.

**Stats**
- Your playtime, most played games and recent sessions. This stays on your PC.

**Also**
- Discord status showing the game you're playing
- Export and import all your settings as one file
- No ads, no tracking

## Skies and textures

The skies and textures are a separate download, so the app stays small. In Spawntrap, go to **World** and click **Get packs** (about 550 MB, one time).

**Add your own sky:** click **Add sky** and pick a folder with 6 images named `back`, `front`, `left`, `right`, `up` and `down` (PNG or JPG). Roblox-style names like `SkyboxBk` work too. You can also pick a folder that has several sky folders inside.

**Delete a sky:** hover over it and click the bin icon.

## Is it allowed?

Changing how Roblox looks (custom skies, textures, shader effects) is a client modification that Roblox doesn't officially allow. Use those features at your own risk. If a Roblox update breaks an effect, Spawntrap turns it off on its own and keeps everything else working.

## Problems or ideas

Open an issue on the [Issues page](https://github.com/Spawnorix/SpawnTrap/issues).

## Building it yourself

You need the .NET 8 SDK.

```
git clone --recursive https://github.com/Spawnorix/SpawnTrap.git
cd SpawnTrap
dotnet publish .\Spawntrap\Spawntrap.csproj -p:PublishSingleFile=true -r win-x64 -c Release --self-contained false -o .\publish
```

Then run `publish\Spawntrap.exe`.

## Credits

- The sharpening effect is based on AMD's [FidelityFX CAS](https://github.com/GPUOpen-Effects/FidelityFX-CAS) (MIT license).
- The animated skies and shader patching are based on [rbxcache](https://github.com/PirxcyFinal/rbxcache) by pirxcy (MIT license).
