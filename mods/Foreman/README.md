# Foreman: simple priority-based job automation

Perhaps the most tedious aspect of base building in vanilla Kenshi is the job system. If you've ever tried automating tasks for a base with dozens of characters, you know what I'm talking about. It's time-consuming, flaky, and rarely works the way you want it.

To address this, I have built a RimWorld-style job priorities system in Kenshi, designed for [MeitouClient](https://github.com/VlcekM/MeitouClient).

Foreman lets you tell your people what they need to do and what to prioritize, but you no longer need to micromanage every single step. You define roles (such as Farmer, Laborer, Smith), assign each type of job a number from 1 (highest priority) to
4 (lowest priority), and assign your characters to roles as you see fit. From this simple definition, your workers figure out what they need to do on their own.

You can also completely ignore roles and assign priorities directly to each character. Or, you can assign a role but still override certain priorities for individual characters as you see fit. The system is designed for maximum flexibility.

## What it does

- **Roles.** You create and name these as you see fit. You give each role a set of priorities, and the characters assigned to that role follow those priorities.
- **Dynamic Job List.** Only jobs which can currently be performed at your base show up. As you advance, more jobs will appear in the list.
- **Exceptions.** Each character assigned to a role can have their own individually-managed exceptions.
- **No running back and forth.** People keep working a job for up to 1 game hour before a higher-priority job calls them away. Exceptions are: treating wounds, rescuing the downed, and
  manning turrets under attack. These always interrupt the current job.
- **Taking turns.** If 2 jobs have the same priority and are both needed, characters will switch back and forth about every 5 real-time minutes (at 1x game speed).
- **Bare rocks.** Iron, copper and stone rocks near your base are mined when you assign mining priorities and there is no mining machine free. No base yet? Select someone at the rocks and press **Mine here**.
- **Full loads.** Stone and ore are processed by the load. Characters shouldn't run back and forth after they mined a single unit.
- **Stock limits.** You can set start and stop points for resources. Start mining iron when you have fewer than 50 in storage, and stop when you have 100, for example. Each base should only consider its own storage.

## Requirements

- MeitouClient 0.52.0 or later. **NOT COMPATIBLE WITH VANILLA KENSHI**
- **The Meitou interface**. The Faithful interface does not show Foreman's window.

## Install

1. Download `MMM-Foreman-<version>.zip` from the [releases page](https://github.com/BigBadBlowfish/ModularMeitouMods/releases) and unzip it into Kenshi's `mods`
   folder, so that `mods/Foreman/Foreman.mod` exists.
2. Turn Foreman on in the Meitou launcher's mod list, and click Arrange.

## How to start

1. Open the Overview, go to the Squads tab and press **Job priorities**. You can also set a key for it.
2. In **Roles**, make a role and number its jobs. Left click to increase priority, right click to decrease. An empty box means that job won't be performed.
3. In **People**, give people the role, and leave their Jobs switch on.
4. In **Stock**, set limits for goods if you want any.

You can change all of this while the game is paused.

## Kinds of jobs

| | |
|---|---|
| Defense and care | Man turrets, rescue the downed, treat wounds, throw out intruders, clear bodies |
| Upkeep | Build and repair, fuel generators, tend automatic machines, haul to storage |
| Food and water | Farm, draw water, mill grain, cook, brew, loot dead animals |
| Raw materials | Mine iron, mine copper, quarry stone, smelt and process stone |
| Crafting | Weave, distill biofuel, armor materials, armor and clothes, weapons, crossbows and bolts, robotics, components, medical supplies, process hemp |
| Learning | Research, train |

Jobs your base has no building or rock for are hidden until you press **Show all jobs**. Foreman tries to sort modded buildings by what they do; otherwise, it places them under **Other machines**.

## Settings

| Setting | Default | |
|---|---|---|
| Hours at one job | 1 | Game hours somebody stays at a job before a higher priority job calls them away. 0 is immediate, as in the original game |
| Rocks near the base | 200 | How far from your buildings bare rocks are mined, in meters. 0 limits this to spots you marked with **Mine here** |

## Good to know

- People without a role or priorities of their own are left alone and keep their own job list.
- Someone's old jobs are put aside when they get a role, and come back when you take it away. Follow and Bodyguard stay. A job you give by hand goes before the role's jobs.
- What to craft or research stays in the game's own queues. Foreman decides who works there, not what they make.
- People only work at buildings within the game's job range, about 650 m.
- Animals take no role.
- A save made with Foreman also opens without it. People then keep the last job list they had, so take their roles away first if you want the old lists back.
- **Grog Machines and Hemp Processors:** on MeitouClient 0.57 to 0.59.2, give whoever works there a Large Backpack. Without one, a bug in those versions can leave them fetching water and putting it back, and nothing gets made. MeitouClient 0.60.0 fixes it ([#4436](https://github.com/VlcekM/MeitouClient/issues/4436)).
- Not tested on Windows or in multiplayer yet.

## Mod compatibility

Foreman doesn't need any other mods.

| Mod | Works together? | |
|---|---|---|
| [Fiefdom](https://github.com/teppuM/Kenshi-Mods-by-Jame/tree/main/fiefdom) | Yes, from Foreman 0.1.1. Roles for residents need Foreman 0.2.0 and Fiefdom 1.3.0 | Foreman runs your squads and the residents you choose. See below |
| Mods that add buildings | Should work | Foreman sorts machines by what they do. The rest are under **Other machines** |
| Mods that give people jobs | Depends on the mod | Foreman rewrites the job list of anyone with a role. If another mod does the same, don't give those people a role |

**Using Fiefdom:**

- **Put Foreman below Fiefdom in the mod list**, or press Arrange in the launcher. Above it, the game doesn't load Foreman.
- To give a resident a role, first give them the job **Foreman** on Fiefdom's Work tab. They then show in the People tab, marked "town", and follow their role during their shift. Without a role they do nothing, and are paid all the same.
- When you take that job away, they stay in the People tab as "Off shift" for up to two game days.
- Other residents don't show in Foreman. Someone who settles in a town gets their role back when they rejoin your squad.
- Stock limits count every storage at a base, Town stock included. When a limit pauses a job, residents stop doing it too.
- If you use disposal boxes, leave **Haul to storage** empty, or your people may fill them.
- If you want to take prisoners, leave **Throw out intruders** empty, or your people may carry them off first.

Other mods haven't been tested. If one doesn't get along with Foreman, please open an [issue](https://github.com/BigBadBlowfish/ModularMeitouMods/issues).

## Problems and ideas

Open an [issue](https://github.com/BigBadBlowfish/ModularMeitouMods/issues). Say which versions of Foreman and MeitouClient you have and which other mods are on.

## More

[Changes](CHANGELOG.md) · [All mods in this repository](../../README.md) · License: [GPL-3.0-or-later](../../LICENSE)
