# Coup de Grâce: finish off the downed

In vanilla Kenshi, a fight ends when everyone on one side is on the ground. Whether they live is up to blood loss and luck. Coup de Grâce, a mod for [MeitouClient](https://github.com/VlcekM/MeitouClient), lets you walk over and end it.

It isn't always that easy. You can't tell from afar whether somebody on the ground is dead, unconscious or faking it, and a tough one may wake up as the blade comes down.

**Your enemies can do it too, and by default they will.** Characters can die for good after a lost fight. If you don't want that, set **Enemies finish the downed** to Off in the mod's settings.

## What it does

- **Coup de grace.** Right-click a downed enemy or neutral to send someone to finish them. Hold Shift to queue it after other orders. It works with bare hands too.
- **Victims can resist.** Someone about to wake up, or playing dead, may get up fast and fight instead. The tougher they are, the likelier. Someone dying or in a recovery coma can't resist.
- **Is he dead?** A downed enemy or neutral shows as **Unknown** until one of your people has checked them. Right-click and pick **Check status**, or **Check all nearby** for everyone within 30 m.
- **Medics matter.** The best medic you have selected does the checking. A poor one can take a living enemy for a corpse, most of all one who is playing dead.
- **Enemies finish your people.** Factions that hate you, and squads you killed someone of, may come for whoever is down once the fight is over.
- **Squads remember you.** Keep attacking a squad that has beaten you, and it warns you, then starts killing. A squad you have beaten is more dangerous still when it gets the better of you.

## Requirements

- MeitouClient 0.52.0 or later. **NOT COMPATIBLE WITH VANILLA KENSHI**
- No other mods. Works with both the Meitou and the Faithful interface.

## Install

1. Download `MMM-CoupDeGrace-<version>.zip` from the [releases page](https://github.com/BigBadBlowfish/ModularMeitouMods/releases) and unzip it into Kenshi's `mods`
   folder, so that `mods/CoupDeGrace/CoupDeGrace.mod` exists.
2. Turn CoupDeGrace on in the Meitou launcher's mod list.

## Settings

| Setting | Default | |
|---|---|---|
| Victims can resist | On | Someone about to wake, or playing dead, may get up and fight as the strike falls |
| Check the downed | On | The downed show as Unknown until one of your people checks. Off: you always see their real state |
| Difficulty | Normal | How easily someone alive is taken for dead. Easy helps your people and makes enemies easier to fool. Hard is the other way round |
| Enemies finish the downed | Rare | How often enemies kill your people who are down. Off, Rare or Often. Off also stops squads from warning you and holding grudges |

## When enemies finish your people

Nobody does it in the middle of a fight, or while one of your people is on their feet within 30 m. They walk over, kneel and check first, so they can be fooled, and your character may resist. Come back, attack them or pick your character up, and they stop.

**Out of hatred.** The chance grows as your relations fall from -50 to -100, and is at its highest for squads you killed someone of. At worst it is 10% each time one of your people goes down on Rare, and 35% on Often. Your last living character is always spared this way.

**Out of patience.** A squad remembers its fights with you for 3 game days after the last one. Attacking it again after it beat you counts as 1 grievance, and beating it counts as 2. When it next wins, it may set out to kill everyone of yours who is down:

| Grievances | Rare | Often | Your last living character, Rare | Often |
|---|---|---|---|---|
| 1 | No | No | Spared | Spared |
| 2 | 10% | 20% | Spared | Spared |
| 3 | 25% | 50% | 12% | 25% |
| 4 | 40% | 75% | 20% | 37% |
| Each one more | +10% | +10% | +5%, up to 50% | +5%, up to 50% |

**Listen to what they say:** the worse the threat, the higher the chance.

Animals, slaves, slavers, Cannibals and Fogmen never do it. Neither does a faction that has a bounty on that character: it would rather arrest them.

## Good to know

- Finishing a neutral is a crime: assault first, then murder. The row in the menu is red when it is one. Checking is never a crime.
- Killing somebody this way gives their squad a grudge, like any other kill.
- **First Aid**, **Repairs** and **Splint Injuries** aren't offered on someone Unknown or taken for dead. Check them first.
- The health bars stay visible, so a careful look can still tell you something.
- Your own people and allies can't be finished, and neither can anyone in a bed or cage or being carried.
- Enemy and neutral animals can be finished too. They never show as Unknown.
- Not tested on Windows or in multiplayer yet.

## For mod authors

Other code mods can use `ICoupDeGraceApi` (mod ID `mmm.coupdegrace`): `AddWish` changes how much an enemy wants to finish one of the player's people, and `Finish` sends a character to finish someone and reports how it ended.

## Problems and ideas

Open an [issue](https://github.com/BigBadBlowfish/ModularMeitouMods/issues). Say which versions of Coup de Grâce and MeitouClient you have and which other mods are on.

## More

[Changes](CHANGELOG.md) · [All mods in this repository](../../README.md) · License: [GPL-3.0-or-later](../../LICENSE)
