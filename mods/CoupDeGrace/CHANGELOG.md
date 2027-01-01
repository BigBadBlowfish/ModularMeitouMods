# CoupDeGrace

## 0.1.0

First release.

- Enemies can kill your people for good by default. Setting: Enemies finish the downed (Off, Rare or Often).
- Coup de grace: right-click a downed enemy or neutral to have a character finish them. Shift queues it.
- Victims about to wake, or playing dead, may resist: they get up fast and fight. Setting: Victims can resist.
- Finishing a neutral is an assault, then a murder.
- Check status: a downed or dead enemy or neutral shows Unknown until one of your people has checked them. The best medic selected goes. A poor
  medic may take someone alive for dead. Check all nearby does the same for everyone within 30 m. Setting: Check the downed.
- Coup de grace on someone Unknown checks first, and spares whoever is taken for dead.
- First Aid, Repairs and Splint Injuries are not offered on someone Unknown or taken for dead.
- Enemies who truly hate you may finish your people after a fight: those far below you in relations, and squads you killed someone of. They check first and
  can be fooled, your people may resist, and your last living character is spared.
- Squads remember their fights with you for 3 game days. Attack one again after it beat you, and it threatens you; keep at it, or beat it, and it may kill
  everyone of yours who is down the next time it wins, more likely each time. If it spares you, it says so. Your last living character is at risk only
  from the third grievance on, and less than the others.
- Setting: Difficulty, how easily someone alive is taken for dead. It counts the other way round for enemies.
- For other mods: `ICoupDeGraceApi.AddWish` adds to how much an enemy wants to finish one of your people.
- For other mods: `ICoupDeGraceApi.Finish` sends a character to finish someone who is down, and reports how it ended.
