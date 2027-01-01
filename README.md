# Modular Meitou Mods

Mods for [Kenshi](https://lofigames.com/) running on [MeitouClient](https://github.com/VlcekM/MeitouClient), the open-source engine for the game. Most of these mods rely on APIs exclusive to MeitouClient, so they are likely impossible in Kenshi, and likely RE_Kenshi, too.

Each mod can function alone, but they are also designed to enhance each other. For example, Foreman and Energy & Fatigue used together will let you schedule sleeping hours in Foreman's job priority screen, and bonuses & penalties from the Traits mod show up in Advanced Stats.

| Mod | What it does | Status |
|---|---|---|
| [Foreman](mods/Foreman/README.md) | RimWorld-style job priorities: give people roles, and they find the jobs themselves | Released |
| [Coup de Grâce](mods/CoupDeGrace/README.md) | Finish off downed enemies and neutrals from the right-click menu. The tough ones may wake up and fight, and your enemies may do the same to you | Released |
| Advanced Stats | A second page in the Stats window: attack speed, damage, top speed, healing and more, with a detailed breakdown of everything influencing it | In development |
| Energy & Fatigue | Characters get tired and have to sleep: in beds, in bedrolls on the road, or on the ground | In development |
| Reputation | Each faction judges how you treat people at your mercy. A hard name frightens squads and raiders off, but brings avengers from the great powers | In development |
| Traits | Up to two traits for each of your people. Each makes them better at something and costs them something else | In development |

## Install

Released mods are on the [releases page](https://github.com/BigBadBlowfish/ModularMeitouMods/releases), one zip each. Each mod's own page says what it needs and how to start.

## Build from source

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download). For Foreman:

```text
dotnet build mods/Foreman/src -c Release
dotnet test mods/Foreman/tests
```

The new `Foreman.dll` is in `mods/Foreman/src/bin/Release/net11.0`. To try it, put it in place of the one in an installed release.

## Problems and ideas

Open an [issue](https://github.com/BigBadBlowfish/ModularMeitouMods/issues) and name the mod, its version and your MeitouClient version.

## AI disclosure

The mods in this repository are created with AI assistance. If you take issue with AI use for code generation, don't use my mods. You should probably not use MeitouClient either, since it was built largely with AI agents.

I am a professional software developer by day, and as much as I would love to write hand-crafted, artisanal code for these mods, I can simply create much more, much faster with AI coding agents. Could I have coded these mods without AI? Yes. Would I have lost interest and abandoned them before creating anything playable? Absolutely.

## License

By BigBadBlowfish. [GPL-3.0-or-later](LICENSE). Not made or endorsed by Lo-Fi Games or the makers of MeitouClient.
