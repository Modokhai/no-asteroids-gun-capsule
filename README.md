# Gun Capsule for No Asteroids

**Works with No Asteroids 1.1.2 (build 18b017536), tested 2026-12-25 with mod version 0.6.1 and MelonLoader 0.7.5.** A later game update may break it.

## Download

**[Download GunCapsule-0.6.1.zip](https://github.com/Modokhai/no-asteroids-gun-capsule/raw/main/GunCapsule-0.6.1.zip)** (11 MB), unzip it, close the game and run `Install.cmd`.
The first game start needs internet and takes a few minutes. MelonLoader is included, without the parts only Mono games use. The mod itself is under 50 KB.

Fly the ship's gun around the asteroid. It is the same gun: same weapon, upgrades, damage, ore and battery.
Flying costs no battery.

## Upgrade levels

Sold as "Gun Capsule" in the engineering bay, Upgrades tab. Not sold in challenges. In co-op only the host buys it.

| Level | Price | Adds |
| --- | --- | --- |
| 1 Gun Capsule | $0.5M | The capsule, with ship slot 1 on left click |
| 2 Twin Mount | $1M | Ship slot 2 on right click |
| 3 Fire Control | $4M | The ship's other guns fire on their own while you fly |
| 4 Thrusters | $7M | More speed (about 90 m/s) and Shift boost. Levels 1 to 3 fly at 50 m/s |

Levels are kept per career in `UserData\GunCapsuleUpgrades.txt`, not in the save. Removing the mod does not refund them.
`UnlockAll = true` in the settings gives every level for testing.

## Controls

Take the ship's gun controls so the gun camera is up, then:

| Key | Action |
| --- | --- |
| G | Launch. Press again near the ship to dock, or hold 1.5 s anywhere to recall |
| Mouse | Look and aim |
| W A S D | Forward, left, back, right |
| Space / Left Ctrl | Up / down |
| Q / E | Roll |
| Left Shift | Boost (level 4) |
| Fire buttons | As at the gun post |

On launch you see the capsule, a small pod carrying a copy of the ship's gun, leave its mount before your view moves into it.
Docking and recall show it coming home. The gun cannot fire during either.

The capsule carries two weapons: ship gun slot 1 on left click and slot 2 on right click.
Guns in the other slots stay on the ship. With Fire Control they fire by themselves while you fly, even if switched off; docking restores your switches. Swap guns on the ship to change the loadout.
Number-key gun switches do nothing in flight; your ship's own gun settings are not changed.

## Co-op

Everyone needs the same mod version. There is one capsule for the crew: anyone can fly it, one at a time, and the others see it.
The host's upgrade level counts. A second gunner keeps the ship's remaining guns.

Tested on 2026-12-25 with two copies on one PC: either player flying, being refused while the other flies, the pilot dropping out, and the guest flying while the host mines.
Not tested: the host flying while a guest mines, Thrusters, and a real game over Steam.

## Installing on another PC

Use the download at the top of this page.

## Settings

`No Asteroids\UserData\MelonPreferences.cfg`, section `[GunCapsule]`, after the game has been run and closed once:
`LaunchDockKey`, `Speed` (1 = normal), `Assist` (0 = pure drift, 1 = gentle braking, 4 = arcade).

## Files

- `src` is the source and `package` holds the installer scripts. The ready-to-run zip also carries MelonLoader.
- To build: `dotnet build src -c Release -p:Game="<game folder>" -p:Net6="<.NET 6 runtime folder>"` with the .NET 8 SDK. Run the game once with MelonLoader first, so it generates the files the build refers to.
- Installed as `No Asteroids\Mods\GunCapsule.dll`, loaded by MelonLoader 0.7.5.

## Turning it off

- Just this mod: delete `Mods\GunCapsule.dll` from the game folder.
- All modding: also delete `winhttp.dll` and the `MelonLoader` folder.

The game's own files were not changed. A game update can break the mod; it then switches itself off and says so in
`MelonLoader\Latest.log`.
