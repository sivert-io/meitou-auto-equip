![Meitou Auto Equip](images/banner.jpg)

# Meitou Auto Equip

Gives everyone the best armour and weapons you own with one click, and tells you what to get next. It was called Outfitter before.

| | |
|---|---|
| **Website** | [mods.sivert.io/auto-equip](https://mods.sivert.io/auto-equip) |
| **Tested on** | Meitou 0.59.2 |
| **License** | [PolyForm Noncommercial 1.0.0](LICENSE.md) |

An unofficial community mod for [Meitou](https://github.com/VlcekM/MeitouClient), the open-source Kenshi client. The Meitou team didn't make it and doesn't endorse it.

## Install

1. [Subscribe on the Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3863589554).
2. Enable **AutoEquip** in the Meitou launcher's mod list.
3. Click **Main menu** in the launcher and load your save from there. Don't use **Continue** the first time. It loads the mods your save was made with, so this one won't be on.

![Main menu in the Meitou launcher, next to Continue](images/launcher.jpg)

Steam keeps it up to date.

**Had it when it was called Outfitter?** Turn on **AutoEquip** once and start with **Main menu**. What you picked for each person is still there. If you installed it without Steam, delete the old `mods\Outfitter` folder first.

<details>
<summary><b>Install without Steam</b></summary>

1. Download **AutoEquip.zip** from the [latest release](https://github.com/sivert-io/meitou-auto-equip/releases/latest).
2. Unzip it into Kenshi's `mods` folder, so you get `Kenshi\mods\AutoEquip\AutoEquip.dll`. With Steam that's usually `C:\Program Files (x86)\Steam\steamapps\common\Kenshi\mods`.
3. Enable it and start with **Main menu**, as above.

To update, close the game and unzip the new release over the old folder. The game locks the mod while it runs.

</details>

<details>
<summary><b>Build from source</b></summary>

Needs the .NET 11 SDK. Run `.\build.ps1`. It builds the mod and copies it to Kenshi's `mods\AutoEquip`. Set `KENSHI_PATH` or pass `-KenshiPath` if Kenshi isn't in Steam's default folder.

</details>

## How to use it

**1. Open the window.** Press **Z**, or click **Auto Equip** above the command dock in the bottom right. If you have Work Manager or Item Finder too, it's in the **Mods** menu there.

![Auto Equip in the Mods menu](images/of_1_menu.jpg)

**2. See what they'd get.** Your people are on the left. Click one to see what they wear now. The green lines show what they'd get, and who or which chest it comes from. The numbers above show what it does to their armour, damage, attack and speed.

![Kang gets a helmet from Rane and boots from storage](images/of_2_plan.jpg)

**3. Pick what matters most.** **Auto** goes by their best skills. If you'd rather have somebody in heavy armour, or quick on their feet, pick it yourself. **Leave** means nobody touches their gear. Your choices are saved with the game.

![Auto picked armour for Kang](images/of_3_focus.jpg)

**4. Click Equip everyone.** They drop what they're doing, get their gear and go back to work. What they don't need anymore goes into storage. Click **Stop** if something comes up. Everyone keeps what they have on right then. **Equip this one** does the same for one person.

![Pieces left to go](images/of_4_running.jpg)

**5. Find out what to get next.** Under each piece is something better to look for. At the bottom is the one thing that would help that person the most. The tips are things shops sell or that you can learn to make.

![Crab Armour would help Kang the most](images/of_5_tips.jpg)

## Good to know

- Nobody walks across the map for a helmet. Only things near them count.
- If you have my Alarm Bell mod, they stop as soon as the bell rings and go where it sends them.
- When somebody has no room for something, like bolts, the message at the end tells you who.
- It leaves locked items, backpacks and spare weapons on the hip alone.
- It needs the Meitou interface, not the classic one.
- It only saves what you picked for each person, so you can remove it whenever you like.
- You can change the key in the game's controls.
- Works with the Fiefdom mod. Townspeople keep the gear they have.

## Something not working?

- Check that the mod is on in the launcher, and that you started with **Main menu**, not **Continue**.
- Z does nothing? Something else may already use that key. Look for **Auto Equip** above the command dock, or in the **Mods** menu.
- Is something in storage never picked? It may be too far away, behind a door they can't open, or no better than what they have.
- Still stuck? [Open an issue](https://github.com/sivert-io/meitou-auto-equip/issues) with your Meitou version and what you see. A screenshot helps a lot.

<details>
<summary><b>Releasing (for maintainers)</b></summary>

- **GitHub:** push a tag like `v0.2.0`. GitHub Actions builds the mod and attaches the zip to a release.
- **Steam Workshop:** run `.\publish.ps1 -Note "What changed"` on Windows. It uploads through the Steam that's running, so there's nothing to sign in to. You need Kenshi installed. The first run creates a private item and saves its id in `workshop/id.txt` (commit it). Add `-Public` to make it public. An optional `workshop/preview.png` (under 1 MB) becomes the Workshop picture.

</details>

## License

[PolyForm Noncommercial 1.0.0](LICENSE.md). Free to use, share and change for anything noncommercial. Commercial use isn't allowed.

## My other mods

Each mod works on its own. [Get them all in one collection.](https://steamcommunity.com/sharedfiles/filedetails/?id=3861093187) Or see them all at [mods.sivert.io](https://mods.sivert.io).

[![Meitou Work Manager](https://raw.githubusercontent.com/sivert-io/meitou-work-manager/main/images/banner.jpg)](https://github.com/sivert-io/meitou-work-manager)

**[Meitou Work Manager](https://github.com/sivert-io/meitou-work-manager)**: Puts everyone in your base on the job they're best at.

[![Meitou Alt Overview](https://raw.githubusercontent.com/sivert-io/meitou-alt-overview/main/images/banner.jpg)](https://github.com/sivert-io/meitou-alt-overview)

**[Meitou Alt Overview](https://github.com/sivert-io/meitou-alt-overview)**: Hold Alt to see what every farm and machine is doing.

[![Meitou Recruit](https://raw.githubusercontent.com/sivert-io/meitou-recruit/main/images/banner.jpg)](https://github.com/sivert-io/meitou-recruit)

**[Meitou Recruit](https://github.com/sivert-io/meitou-recruit)**: Pay people to join, or turn your prisoners into recruits.

[![Meitou Item Finder](https://raw.githubusercontent.com/sivert-io/meitou-item-finder/main/images/banner.jpg)](https://github.com/sivert-io/meitou-item-finder)

**[Meitou Item Finder](https://github.com/sivert-io/meitou-item-finder)**: Type a name, and every chest, machine and person that has it lights up.

[![Meitou Alarm Bell](https://raw.githubusercontent.com/sivert-io/meitou-alarm-bell/main/images/banner.jpg)](https://github.com/sivert-io/meitou-alarm-bell)

**[Meitou Alarm Bell](https://github.com/sivert-io/meitou-alarm-bell)**: Ring a bell when raiders come. Fighters take their posts, everyone else hides.

[![Meitou Raid Warning](https://raw.githubusercontent.com/sivert-io/meitou-raid-warning/main/images/banner.jpg)](https://github.com/sivert-io/meitou-raid-warning)

**[Meitou Raid Warning](https://github.com/sivert-io/meitou-raid-warning)**: See who's coming to your base, how many they are and when they get there.

[![Meitou Shop](https://raw.githubusercontent.com/sivert-io/meitou-shop/main/images/banner.jpg)](https://github.com/sivert-io/meitou-shop)

**[Meitou Shop](https://github.com/sivert-io/meitou-shop)**: People from the towns near you come to your base and buy your stuff.

[![Meitou Rescuer](https://raw.githubusercontent.com/sivert-io/meitou-rescuer/main/images/banner.jpg)](https://github.com/sivert-io/meitou-rescuer)

**[Meitou Rescuer](https://github.com/sivert-io/meitou-rescuer)**: Your wounded get carried to a bed.

[![Meitou Stock Warning](https://raw.githubusercontent.com/sivert-io/meitou-stock-warning/main/images/banner.jpg)](https://github.com/sivert-io/meitou-stock-warning)

**[Meitou Stock Warning](https://github.com/sivert-io/meitou-stock-warning)**: Tells you before the food runs out.

[![Meitou Unload](https://raw.githubusercontent.com/sivert-io/meitou-unload/main/images/banner.jpg)](https://github.com/sivert-io/meitou-unload)

**[Meitou Unload](https://github.com/sivert-io/meitou-unload)**: Everyone empties their bags into the right chests.

[![Meitou Sell Junk](https://raw.githubusercontent.com/sivert-io/meitou-sell-junk/main/images/banner.jpg)](https://github.com/sivert-io/meitou-sell-junk)

**[Meitou Sell Junk](https://github.com/sivert-io/meitou-sell-junk)**: Sell all your rusted swords with one click.
