![Meitou Outfitter](images/banner.jpg)

# Meitou Outfitter

Gives everyone the best gear you own with one click, and tells you what to get next.

| | |
|---|---|
| **Tested on** | Meitou TODO |
| **License** | [PolyForm Noncommercial 1.0.0](LICENSE.md) |

An unofficial community mod for [Meitou](https://github.com/VlcekM/MeitouClient), the open-source Kenshi client. The Meitou team didn't make it and doesn't endorse it.

## Install

1. [Subscribe on the Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=__WORKSHOP_ID__).
2. Enable **Outfitter** in the Meitou launcher's mod list.
3. Start with **Play** and load your save. **Continue** loads the mods the save was made with, so a newly enabled mod won't load.

Steam keeps it up to date.

<details>
<summary><b>Install without Steam</b></summary>

1. Download **Outfitter.zip** from the [latest release](https://github.com/sivert-io/meitou-outfitter/releases/latest).
2. Unzip it into Kenshi's `mods` folder, so you get `Kenshi\mods\Outfitter\Outfitter.dll`. With Steam that's usually `C:\Program Files (x86)\Steam\steamapps\common\Kenshi\mods`.
3. Enable it and start with **Play**, as above.

To update, close the game and unzip the new release over the old folder. The game locks the mod while it runs.

</details>

<details>
<summary><b>Build from source</b></summary>

Needs the .NET 11 SDK. Run `.\build.ps1`. It builds the mod and copies it to Kenshi's `mods\Outfitter`. Set `KENSHI_PATH` or pass `-KenshiPath` if Kenshi isn't in Steam's default folder.

</details>

## How to use it

**1. TODO first step.** TODO say where to click.

![TODO what the picture shows](images/TODO.png)

## Good to know

- TODO limits, and what to do before removing the mod.

## Something not working?

- Check that the mod is on in the launcher, and that you started with **Play**.
- TODO the button or menu people won't find, and what it needs before it shows.
- Still stuck? [Open an issue](https://github.com/sivert-io/meitou-outfitter/issues) with your Meitou version and what you see. A screenshot helps a lot.

<details>
<summary><b>Releasing (for maintainers)</b></summary>

- **GitHub:** push a tag like `v0.2.0`. GitHub Actions builds the mod and attaches the zip to a release.
- **Steam Workshop:** run `.\publish.ps1 -User <steam name> -Note "What changed"`. It needs [SteamCMD](https://developer.valvesoftware.com/wiki/SteamCMD) and asks you to sign in. The first run creates a private item and saves its id in `workshop/id.txt` (commit it). Add `-Public` to make it public. An optional `workshop/preview.png` (under 1 MB) becomes the Workshop picture.

</details>

## License

[PolyForm Noncommercial 1.0.0](LICENSE.md). Free to use, share and change for anything noncommercial. Commercial use isn't allowed.

## My other mods

Each mod works on its own. [Get them all in one collection.](https://steamcommunity.com/sharedfiles/filedetails/?id=3861093187)

[![Meitou Work Manager](https://raw.githubusercontent.com/sivert-io/meitou-work-manager/main/images/banner.jpg)](https://github.com/sivert-io/meitou-work-manager)

**[Meitou Work Manager](https://github.com/sivert-io/meitou-work-manager)**: Puts everyone in your base on the job they're best at.

[![Meitou Alt Overview](https://raw.githubusercontent.com/sivert-io/meitou-alt-overview/main/images/banner.jpg)](https://github.com/sivert-io/meitou-alt-overview)

**[Meitou Alt Overview](https://github.com/sivert-io/meitou-alt-overview)**: Hold Alt to see what every farm and machine is doing.

[![Meitou Recruit](https://raw.githubusercontent.com/sivert-io/meitou-recruit/main/images/banner.jpg)](https://github.com/sivert-io/meitou-recruit)

**[Meitou Recruit](https://github.com/sivert-io/meitou-recruit)**: Pay people to join, or turn your prisoners into recruits.
