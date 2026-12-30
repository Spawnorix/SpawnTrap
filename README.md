<div align="center">

<img src="Spawntrap/Resources/Logo.png" width="120" alt="Spawntrap logo">

# Spawntrap

**A free Roblox launcher for Windows that makes your games look better.**

[![Latest version](https://img.shields.io/github/v/release/Spawnorix/SpawnTrap?style=for-the-badge&color=ff2e3a&label=version)](https://github.com/Spawnorix/SpawnTrap/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/Spawnorix/SpawnTrap/total?style=for-the-badge&color=ff2e3a)](https://github.com/Spawnorix/SpawnTrap/releases)
[![License](https://img.shields.io/github/license/Spawnorix/SpawnTrap?style=for-the-badge&color=ff2e3a)](LICENSE)

### [Download Spawntrap](https://github.com/Spawnorix/SpawnTrap/releases/latest)

<img src=".github/images/intro.webp" width="800" alt="Spawntrap intro: games before and after">

</div>

You open Roblox through Spawntrap instead of the normal launcher. It keeps Roblox up to date, and adds settings for performance, how the game looks, and running more than one Roblox at a time.

## Before and after

| Rivals | Dan's Diner |
| :---: | :---: |
| ![Rivals before and after](.github/images/before-after-rivals.jpg) | ![Dan's Diner before and after](.github/images/before-after-diner.jpg) |

## Features

| Feature | What you get |
| --- | --- |
| **Skies** | Custom and animated skyboxes, or add your own |
| **Weather** | Rain, snow, lightning, fog and wet ground |
| **Textures** | Dark, Realistic dark, Ultra Realistic, Smooth and Pixel packs, or import your own |
| **Light and shadow** | Soft shadows that are sharp up close and blurry further away, sun rays, bloom and neon glow |
| **Surfaces** | PBR materials, gloss, reflections and better water |
| **Color and lens** | Tone, sharpening, film grain, and a switch to turn off a game's color correction |
| **Performance** | Potato, Balanced and Max presets in one click, an FPS cap, and optional Windows and NVIDIA tweaks |
| **Multiple windows** | Run more than one Roblox at the same time, arranged in a grid automatically |
| **Per-game settings** | Save different settings for each game. They switch when you join |
| **Stats** | Playtime, most played games and recent sessions. This stays on your PC |
| **Also** | Discord status, and export or import all your settings as one file. No ads, no tracking |

The heavier effects cost FPS. Start with a preset, then change what you like.
## Download

1. Download the `Spawntrap-v….exe` file from the [Releases page](https://github.com/Spawnorix/SpawnTrap/releases/latest).
2. Run it and follow the installer.
3. From then on, joining a game on the Roblox website opens it through Spawntrap.

You need Windows 10 or 11 and the [.NET 6 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/6.0). If you don't have it, Windows will offer to download it the first time you run Spawntrap.

Windows may show an "unrecognized app" warning, because the app isn't signed. Click **More info**, then **Run anyway**.

Spawntrap updates itself when a new version comes out.

## Skies and textures

The skies and textures are a separate download, so the app stays small. In Spawntrap, go to **World** and click **Get packs** (about 660 MB, one time).

**Add your own sky:** click **Add sky** and pick a folder with 6 images named `back`, `front`, `left`, `right`, `up` and `down` (PNG or JPG). Roblox-style names like `SkyboxBk` work too. You can also pick a folder that has several sky folders inside.

**Delete a sky:** hover over it and click the bin icon.

**Texture packs:** pick one under **Textures**. Ultra Realistic uses real photo scans, Smooth removes all texture so players stand out, and Pixel gives a blocky look. They change Roblox's built-in materials (brick, wood, grass, concrete and so on). Games that only use SmoothPlastic or their own materials won't change much.

**Add your own textures:** click **Add textures** and pick a texture pack .zip, or images named after a material, like brick.png or grass_normal.png. Materials: aluminum, brick, cobblestone, concrete, diamondplate, fabric, glass, granite, grass, ice, marble, metal, pebble, plastic, rust, sand, slate, water, wood, woodplanks. To remove one, pick it and click the bin icon.

## Is it allowed?

Changing how Roblox looks (custom skies, textures, shader effects) is a client modification that Roblox doesn't officially allow. Use those features at your own risk. If a Roblox update breaks an effect, Spawntrap turns it off on its own and keeps everything else working.

Spawntrap doesn't inject anything into the Roblox client or modify its memory. It does change files in Roblox's folder.

**Risky mods** (Smooth R6 body and `.mesh` files) are off by default. They are against Roblox's rules and could get your account banned.

Spawntrap is not made by or connected to Roblox.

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

- Forked from Corestrap, formerly [Bloxstrap](https://github.com/bloxstraplabs/bloxstrap) (MIT license).
- The sharpening effect is based on AMD's [FidelityFX CAS](https://github.com/GPUOpen-Effects/FidelityFX-CAS) (MIT license).
- The animated skies and shader patching are based on [rbxcache](https://github.com/PirxcyFinal/rbxcache) by pirxcy (MIT license).
- The Ultra Realistic and Realistic dark textures are made from [ambientCG](https://ambientcg.com) scans (CC0).
