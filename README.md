# Spawntrap

A custom Roblox launcher for Windows. It installs and updates Roblox, applies your mods, and adds a few things on top:

- **Performance presets**: Potato / Balanced / Max graphics in one click (only uses FastFlags Roblox still allows)
- **Multi-instance**: run several Roblox windows at once
- **World**: custom skyboxes and a dark texture pack (from Roblox_Util) that stay applied after Roblox updates
- **Stats**: local play history (playtime, most played games, recent sessions). Nothing is sent anywhere.

There is no telemetry and no newsfeed.

## Build

Needs the .NET 8 SDK (it builds the .NET 6 desktop app).

```
dotnet publish .\Spawntrap\Spawntrap.csproj -p:PublishSingleFile=true -r win-x64 -c Release --self-contained false -o .\publish
```

Run `publish\Spawntrap.exe` to install. `Spawntrap.exe -quiet` installs silently.

## Packs

Skies and textures live in `%LocalAppData%\Spawntrap\Packs`:

```
Packs\skyboxes\<Name>\sky512_{bk,dn,ft,lf,rt,up}.tex   (+ preview.png)
Packs\darktextures\...                                 (same layout as PlatformContent\pc\textures)
```

Use **World → Import packs** and pick a folder that contains `skyboxes` and/or `darktextures`.

## Animated sky and game skies

- **World → Animated sky** rebuilds the sky shaders in Roblox's `shaders_d3d11.pack` with a moving effect (or a GIF) and puts the result in the Modifications folder. It shows in every game. The first build of a sky can take a minute; compiled shaders are cached in `%LocalAppData%\Spawntrap\SkyShaders`.
- **World → Replace game skies** finds games' own skyboxes in Roblox's asset cache (`%LocalAppData%\Roblox\rbx-storage`) by matching the face edges, and rewrites them with the chosen sky on each launch. Play a game once so its sky is cached; it changes from the next launch. Turning it off deletes those cache entries so Roblox downloads the originals again.

Both are client modifications Roblox doesn't allow; use them at your own risk.

## Credits

The sharpening in World → Look is a port of AMD's [FidelityFX CAS](https://github.com/GPUOpen-Effects/FidelityFX-CAS), MIT license (see `Spawntrap\Resources\Skies\LICENSE-FidelityFX-CAS.txt`).

The animated sky shaders, the shader pack patching and the cache checksum key come from [rbxcache](https://github.com/PirxcyFinal/rbxcache) by pirxcy, MIT license (see `Spawntrap\Resources\Skies\LICENSE-rbxcache.txt`).
