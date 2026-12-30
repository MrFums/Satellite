# Changelog

## 2.1.0

Both versions:

- Walking in and out of buildings is a lot lighter on the graphics card. The map used to load the whole building again at every doorway, up to 150 MB of pictures and more on Interchange. Now it only makes the part on your screen and keeps the last few, so going back in is instant
- Clicking through a building's floors is instant now. The other floors get loaded in the background while you're looking at one, so you don't sit there waiting every time
- SAIN 5's combat tactics show on the live map and in recorded raids: quick peeks, who does what in a squad, why they push, healing (by Chazut). Needs SAIN 5.0.0-rc5 or newer. SAIN 4.5.1 with COMET still works like it did
- Bots telling their squad where an enemy is show up in recorded raids with SAIN 5 too
- Fixed black squares in the map, mostly on phones. A piece of the map that failed to load was never asked for again, now it is
- Names on the map (transits, extracts, quests, loot) no longer get cut off halfway after you drag the map
- On a phone, bots standing close together keep their names. Before, some had none until you zoomed in
- Shorter text under bots: "Player scav" instead of "AI player scav", and one "Normal" when the difficulty and the SAIN personality are both Normal
- The Minimal preset shows scav names too
- Server admins can pick what everyone gets to see right on the page now, no more editing config.jsonc and restarting. It's in Settings > What everyone sees, and you sign in with your SPT server admin login
- Only server admins can delete recorded raids now, or change how many are kept. Same SPT admin login. On the PC the server runs on you don't need to sign in
- BTR stops have their names on the map now, the same ones the driver uses (Sawmill, Rodina Cinema and so on), in whatever language you've got the page in
- You can have containers and bodies light up when there's an item in them worth 50k, 100k, 150k or 200k and up. Off until you pick one, under Loot, with its own colour (by nanomoeamezao, #10)
- Your friends' bodies always stay on the map, Fika players and your own Pit FireTeam bots, even with the other corpses off. There's a switch for it under Corpses

SPT 5.0:

- Fixed a freeze (up to 0.3 s) when the first grenade or explosion of a raid went off, or the first padlock got shot. It was Satellite looking up what every padlock on the map locks
- Labs and Factory: fixed the spots where the floor buttons went away and every floor was drawn on top of each other, like the Labs tunnels

SPT 4.1:

- Fixed bot voice calls and squads sharing where an enemy is not showing at all for some people with SAIN. It came down to which mod the game loaded first

## 2.0.2

Both versions:

- Bosses and anyone else set to Area keep their circle the whole time they're alive. It used to fade out when they stood still for 30 seconds, and never showed for bots ORBIT had parked

SPT 5.0:

- Quests that have you mark something or leave an item somewhere now show the spot on the map, like Health Care Privacy - Part 1 (Forge #4)

## 2.0.1

Same version for SPT 5.0 and SPT 4.1 from here on, both built from the same code.

SPT 5.0:

- Transits show on the map all the time now, like the extracts. Before, they only turned up once you were in a raid, and never in one on a Fika headless
- Ghost hearing shows which ORBIT bots heard a sound and which went to look (by Chazut)

SPT 4.1:

- Fixed the transits being in the wrong spots on the Classic and Halloween Factory add-ons

## 2.0.0 (SPT 5.0)

- Works with SPT 5.0, with every map rescanned in the new game
- All 19 maps are in the one zip, no add-ons to download. Icebreaker, Terminal, the tutorial, dark Labs and the infected Factory and Labs are in there too
- Padlocked crates are marked, and go green once the lock's shot off
- Main story quest items and places are on the map, with their own colour and switches
- Hold Shift over a container to see what it can hold, sorted by type. Do it over a bot to see everything it's carrying
- Cash shows how much can spawn, in its own currency
- Raid list puts PMC teams together and says which mod is running each bot
- Raid timer in the top bar, and team numbers in the kill feed
- ORBIT goals say what the squad's there to do, and loot goals show the area they cover
- A Fika raid with friends is one raid in Raid history instead of one each
- Raid history has its own switches in `config.jsonc` for loot, locks, bot details and so on
- Settings have their own window, the same on the live map and in Raid history
- New settings for full item names, hiding loot spawn points and keeping every container on the map when zoomed out
- On phones the Raid list has its own button
- The map runs a lot faster, mostly on phones and in Firefox
- The map stays sharp while you zoom
- Fixed the map jumping out of the building when you go up the stairs

## 2.0.0 (SPT 4.1)

What's new since 1.1.1. The SPT 5.0 version's page and fixes, brought back to SPT 4.1.

- Hold Shift over a container to see what it can hold, sorted by type. Do it over a bot to see everything it's carrying
- Cash shows how much can spawn, in its own currency
- Raid list puts PMC teams together and says which mod is running each bot
- Raid timer in the top bar, and team numbers in the kill feed
- Ghost hearing shows which ORBIT bots heard a sound and which went to look (by Chazut)
- ORBIT goals say what the squad's there to do, and loot goals show the area they cover
- A Fika raid with friends is one raid in Raid history instead of one each
- Raid history's list comes in pages, and a raid's Overview has a map of the kills and paths
- Raid history has its own switches in `config.jsonc` for loot, locks, bot details and so on
- Settings have their own window, the same on the live map and in Raid history
- New settings for full item names, hiding loot spawn points and keeping every container on the map when zoomed out
- On phones the Raid list has its own button
- The map runs a lot faster, mostly on phones and in Firefox
- The map stays sharp while you zoom
- Transits show on the map all the time now, like the extracts. Before, they only turned up once you were in a raid, and never in one on a Fika headless
- Fixed the Halloween Labs add-on having no extracts, containers or loot spots on the map
- Fixed Raid history saying "Ended abruptly" when you extracted or died in a raid on a Fika headless
- Fixed bots killed on a mounted gun still showing as alive (#9)
- Fixed the map jumping out of the building when you go up the stairs

## 1.1.1

- A replay's timeline pressed or dragged: every marker is at once where the recording has it at that moment. Markers no longer glide, or jump, there from where they were before.
- A replay played fast (4×, 8×, 16×): the markers move as smoothly as at 1×, where they jumped from place to place.
- In a building, with Grey round a floor on, the map round it is greyed all at once instead of picture by picture: it looks the same, and moving the map is much quicker in Firefox.
- Raid history has marker switches of its own: `"history": { "markers": { ... } }` in config.jsonc, every kind on as shipped. A kind the live map's `"markers"` keeps off (enemy PMCs, say) is still recorded for the replay, and a kind `"history"` `"markers"` turns off is left out of the recording.
- A raid with a kind in it that the live map keeps off opens in Raid history once the raid is over, not while it's still going.
- ORBIT's goals in the normal replay (by Chazut): a full loot sweep has its own badge (F) and name, and its state follows the recording; spawn rushes, boss rushes and the other rush targets are named.
- COMET's tactics in the normal replay (by Chazut): bots preparing, faking and crossing doorways, covering the entry team, holding fire for teammates, moving to cover and ending a search, over the bot's marker and in the followed bot's line. Settings > COMET actions picks which show (all but Lowered sights while moving and Moved head in combat, as shipped).
- COMET's reason for avoiding something is read from the event itself.

## 1.1.0

- On a phone, History is the last of the buttons down the map's right edge, and takes you to the raid history.
- On a phone, the buttons down the map's right edge say what they are under their icons: Map, Whole map, Buildings, Full screen, History.
- Raid history on a phone: every table is a list of cards, one a row, each line named by its column, so nothing is scrolled sideways. A raid's card has the map and how it went on top, then whose, when, how long, the kills and View and Map.
- Raid history's list of raids comes in pages, 25 raids a page to begin with (25, 50 or 100, picked under the table and kept). Under the table: which raids are shown ("Raids 26–50 of 246"), Previous and Next, and the pages by number. Coming back from a raid goes back to the page it was on.
- A raid's Overview says when it was played: the time it began, big, with its date under it, among the tiles at the top, and the date with the times it began and ended first in The raid. It was only in the raid's head, where the history page's slim top row hides it.
- A raid's Overview tiles fill whole rows: one row on a wide screen, two of five, or on a phone How it went over four rows of two. None is left alone on a row of its own.
- A raid's Overview has the raid's map: where each kill was (a cross in the colour of who was killed, ringed for a player's kill), the players' paths in bold and the PMC bots' thin, and where each came in. Pointing at a kill on the map says who killed whom, and pointing at one in the kill list lights it on the map. Pressing a kill opens that fight on the Map tab, and pressing anywhere else opens the Map tab. On a wide screen (1900 px and up) the page grows and the map is a column down the right that stays in view while scrolling. Narrower, it's one of the cards, two by two with the others.
- Prices go by Loot > Filters > Prices alone, whoever is playing: Flea is the flea's price, Trader the most a trader pays (at its best loyalty level), and Most it sells for (the default) whichever of the two is more. A player's level, unlocked traders and loyalty no longer count. They made a Fika headless's profile (level 1, no flea) price everything at a trader's (KEK tape 5,760 ₽, Salewa 3,622 ₽), on its raids and on the page while a test headless was the game heard from last. A replay prices everything at today's prices too: what each one wears and carries, and the loot lying about. It used to keep the prices from when it was recorded, so raids recorded before this fix showed the old too-low prices.
- Raid history's list has the bots of each raid: all of them (Bots), then the Scavs (sniper Scavs too), the bosses with their followers (the Goons too) and the PMCs, each a column. On a phone they're in the Bots line. The server counts them as a raid is recorded. Raids recorded before are counted once in the background, and only their bots: their loot keeps the prices it was counted at.
- Raid history's ★ tag says which record a raid holds ("★ Most kills, Best loot"), not only "Record".
- Raid history's map on a phone: ▴ at the end of the map's tools puts the raid's head away, up off the screen, so the map has the room. A tab with the raid's name stays at the top; pressed, the head comes back down.
- Raid history's map on a phone: ▾ at the end of the replay's buttons puts them away, leaving play, the times and the timeline; ▴ brings them back.
- A loot spawn's or container's card stays beside it as the map is dragged or zoomed, and is out of sight while that's off the screen. It stayed where it opened on the screen.
- The markers keep to the map while it's dragged or zoomed in Performance mode: between drawings they move and size with it, where they slid about.
- Interchange's mall: the floor at the car park is Parking, the shop floors over it 1st floor and 2nd floor; the levels under it (Interchange backport) are Underground.
- A loot spawn or a container pressed: everything it can spawn or hold, in a card that stays open, in columns side by side. Press Item, Chance or Flea at the top of a column to sort by it; press again for the other way. Escape or a press anywhere else shuts it.
- A loot spawn's "if it spawns, one of" chances add up to 100% as shown: rounding no longer leaves 99.8% (41, 36, 13 and 10, not 41, 36, 13 and 9.8). Equal chances always show equal: eight at 12.5% show as 12.5%, not as 12 and 13.
- A container's "There in ...% of raids" is worked out as SPT picks the containers of a raid: by its group (so many of these bags, so many of those barrels), and those in no group drawn again among themselves. It was the container's own chance alone. Maps where SPT puts every container out show them all there. What a map is worth in Explore goes by the same chances.
- A container lists everything it can hold, not its likeliest 60: keys in jackets and drawers, scopes in weapon boxes and the rest are found by a search, and are in its card.
- A quest item always put in one container is in that container's list and card, at 100%, and found by a search.
- A loot spawn lists its likeliest 40 things and every rare one, as before; when that leaves some out, its card and the box by the pointer say how many, and how likely they are together.
- What SPT never spawns isn't listed: items on SPT's loot blacklist (configs/item.json `lootableItemBlacklist`, and what mods add to it), Christmas's containers and spawns while it isn't Christmas, the spawns a map's `looseLootBlacklist` takes out. Events' items out of season are left out only while no event is on, as SPT does.
- A spawn point that always spawns (forced, or marked to spawn always) shows the one thing SPT puts there.
- The static loot multiplier (configs/location.json `staticLootMultiplier`) counts, and both multipliers take their `default` for a map that isn't listed.
- Why (a replay's Bots tab, while a bot is followed): who's in control of it (COMET in a fight, ORBIT, asleep as ORBIT's ghost, getting unstuck), ORBIT's goal and why it's leaving the raid, COMET's move with every option it weighed (each one's score, and why it could or couldn't), what else COMET has it doing (medical, reloads, searching, its squad's plan), and its moves before, each pressed to go there. A line over the replay's bar, by the followed bot's name, says COMET's move now and why. COMET's decisions are recorded with each raid for this (`history.comet`, on): what the Why panel shows, a few percent of a raid's size. `history.cometDebug` records all of what COMET says.
- Why a squad leaves the raid: ORBIT's reason ("all mains done", "loot ≥ 400k₽", "raid time low") is in the bot's card, and a "Heading out" event in the raid's events, on the live map and in replays.
- The replay's timeline, as Raid Review's: a skull on the bar's top edge for every kill (gold-ringed for your own, black for your death), a thin line down at each, and the fight it ended a faint red band behind it, as long as the fight lasted: from the first shot either fired, the first time either was hurt, or the start of the fighting either was in. Pressing a skull or a fight plays it from its start, following the killer. A kill ORBIT settled away from the player, with no fight recorded, is only its line. Loot sprees are gold. The playhead's dot can be dragged.
- An event pressed in a replay plays the raid from a moment before it.
- The Behaviour tab has COMET's moves as sorts of their own (pushing, holding, crossfire, taking cover, searching, reloading or healing, after the fight).
- Raid history shows everybody, whatever the live map shows: who the live map has switched off or shown as a rough area is still in the replay, its Raid list and its heat map.
- Replays always name everyone, and a body's loot is said by the pointer (what its owner last carried, before the body is recorded).
- Pick-ups worth at least (Loot): pick-ups on the map by their own worth, apart from Worth at least, to see everything bots pick up without every cheap thing lying about.
- What bots put in their secure container: listed in the bot's card as "Put in its secure container (can't be looted)", and never counted in what it's worth. Loot > Bot loot > Secure container lists all of its secure container.
- A bot's card by the pointer is two columns: what it is and its health beside what it wears and carries. Gear in full and What it carries in full (Bot loot) fold either into one line.
- Mark wishlist items (Loot, on): loot on your wishlist, and the containers and bodies holding it, with a blue star and ring, whatever it's worth.
- Manage recordings: every raid with its size, sortable by any column, and Trim recordings: delete every raid where you got no kills, you died, a run-through, one that ended abruptly, one shorter than 5 minutes or a map scanner run (a raid holding a record kept unless asked).
- Mod soldiers' teams (People and bots, on): ISB, Black Division, RUAF, UNTAR and mercenaries numbered by squad as PMCs are.
- Trails are in team colours with Team colours on.
- Ring round the one followed (Markers and names): the blue ring can be switched off. Names and What they're doing have their own sizes under Text size.
- Doors say Unlocked, Opened or Shut as they happened. A bot reloading isn't a pick-up or a drop, and a grenade thrown isn't a drop.
- Room light switches aren't recorded; the raid's Switches fold and the timeline's switch rows show only switches somebody flipped.
- Every search box has an ✕ to clear it.
- Quest goals done in a raid stay off the map once the quest's last goal is done too, and it's ready to hand in.
- A raid that's slow to load is recorded in full.
- Why: who's in control of a bot is as its marker has it at that moment, and COMET's moves after a fight and in a crossfire show as its move.
- An exported raid's zip is named by when it was, the map, and PMC or Scav (`Satellite-raid-20261126-160354-Customs-PMC.zip`).
- The live map and Raid history keep their own settings: a change on one never changes the other (only the language is one for both). The live map's menu has no History tab or replay settings; Raid history is at the top of the page, with its replay settings beside the replay.
- Either page can copy groups of settings from the other (colours, markers and names, kill feed and more): Presets > Copy from Raid history on the live map, Copy from the live map in Raid history's settings.
- The Raid list is tidier: each row is the name with its team, distance and level, and under it what it's doing and what it's worth. Difficulty, SAIN personality and health in numbers are said when the row is pointed at. The counts at the top show only in Nearest order (each group's title says them otherwise).
- The heat map shows where people went and how many of them: each person counts once in each place, however long they stood there, so routes show as plain bands, red where many went the same way, and nobody camping one spot makes a red blot. The bands are the same few pixels wide at any zoom.
- Grow with the zoom (Settings > Markers, off): markers, loot and their labels grow as you zoom in and shrink as you zoom out, as the map does (less, between 0.6× and 1.5×). Marker size is their size at a middle zoom.
- People and bots are all one size on the map. Bigger me, bosses and friends (Settings > Markers, off) draws your marker, bosses' and friends' a little bigger, and whoever the map follows bigger again.
- Drop, a marker shape (Settings > Markers): a round body narrowing to a point the way they face.
- The other marker shapes are redrawn: Circle with a pointer is a dot with a broad arrowhead ahead of it, its tip rounded off (and Circle with a dart, a new shape, the same with a slim dart), Chevron has slim arms to a sharp point, Dot with a view cone has a smaller dot and a cone that fades out with distance, and Dot is smaller.
- Raid history's legend says only what the marks mean (the Raid list under it already shows who's on the map and their teams), folded to begin with.
- The menu's settings are grouped under plain headings in every tab, and Pick-ups worth at least is a value of its own (a page set to "as Worth at least" keeps what that was).
- Loose loot on your wishlist has a blue star badge of its own, as found-in-raid needs have.
- The live map's menu and Raid list, put away, leave a tab on the screen's edge to bring them back, as Raid history's Details does. Raid history has a Menu at the top right, opening its settings.
- Prices (Loot > Filters) has "Most it sells for", the new default: the flea price or the best trader's, whichever pays more. Below the flea's unlock level, and for items that can't go on the flea, it's the best trader's that you have unlocked, at your loyalty level. "Trader only" is always the best trader's, "Flea only" always the flea's (as before), and "Handbook only" the handbook's.
- The server adds the options a newer Satellite brings to `config.jsonc` when it starts, with their comments, keeping your own settings.
- `LICENSE.md` covers the map scans too (`LICENSE-MAPS.md` is merged into it).
- Raid history: the server records every raid, whether the page is open or not, and keeps it. **Live map | Raid history** at the top of the page leads to it, at `/satellite/raids/`, laid out as Raid Review's. Raid Review (by ekky and Chazut) is merged into Satellite: everything it showed of a raid is here.
  - **Recent raids**: every raid as a table (player, type, map, how it went, time in raid, when, kills), with Refresh and Import raid. Records at the top (raids, time in raid, survived, kills, what was looted, the most played map, best loot, most kills and more), for all players together or one at a time: each game with Satellite records its own raids.
  - **A raid**: Overview (the raid at a glance, every kill in order, teams and a leaderboard), Stats (charts over the raid, your health among them), Timeline (every kill, pick-up, drop, grenade, extraction and switch, filtered by sort), Behaviour (what every bot was doing, a bar each) and Map. Every view has its own address, so it can be bookmarked or opened in another tab. Export raid and Delete raid in its head.
  - **The map of a raid**: a replay with a timeline (the kills along it as pins, the fights as red bands), play at ½× to 16×, a heat map, trails, a minimap, and beside it, as of the moment shown: raid events, loot, switches, ghost hearing, bot objectives, fields, ORBIT's objectives, QuestingBots' quests, airdrops and every bot's inventory. Pressing a kill plays its fight.
  - **What's kept** (Manage recordings): the newest so many raids and/or so many MB, for everyone or each player's own. A raid that holds a record is kept until another beats it; imported raids are never deleted to make room. `config.jsonc` has `history.record` and `history.keep`.
  - Raids Raid Review recorded can be imported: from a Raid Review folder beside Satellite, or from a zip Raid Review exported. Raids can be exported as a zip and imported on another Satellite.
  - Recorded: who was where, kills, shots, what each bot had decided (SAIN's or the game's), pick-ups, drops, grenades, bot levels and sides, downed players, Fika's other players, Phobos's field, and the loot of the time.
- The game's own maps and the backport add-ons are well under half the size to download (the main zip from about 410 MB to about 160 MB). The pictures are 12 pixels to a metre instead of 16, which looks the same, and each building floor's pictures keep only the buildings: the rest was never shown. The snow and late autumn maps and the other add-ons are as before.
- The bar at the top is one slim row across the screen, not a line of separate buttons over the map: Satellite's logo, whose game and the map, the search, the Raid list and Follow, then Whole map, Buildings and Full screen as icons (named when pointed at), the language and the menu. The Raid list and the menu start under it. Its boxes keep their size while the page loads and the game connects.
- The map's own pointer shows from the moment the page opens, not the computer's busy pointer while it loads: its pictures are part of the page.
- REC in the top bar of the live map: blinking while the raid shown is being recorded, grey ("REC off") when recording is stopped, and not there otherwise. When a recorded raid ends, a note says it's in Raid history; pressed, it opens it. Pressed, it stops recording, the raid going on and every one after, until pressed again; a server restart keeps it stopped. The raid history says so, with a way to start it again (also under Manage recordings, which is where it is on a phone).
- The replay's timeline is red over each fight, from its first shot to the kill, with a line down the bar at each kill (gold for your own). Along its foot, loot sprees: somebody picking up five things or more in a short while (a bot clearing a marked room), pointed at for who and how much, pressed to go there following them (cog > Loot sprees). Sprees at the same time sit one over another, so none hides another.
- The panel beside a replay's map has four tabs, Events, Bots, Loot and Settings, instead of one long column of folds. Settings has the live map's settings that change what a replay shows, in groups: markers and names, people and bots, what's drawn on the map, ORBIT, floors, loot, the kill feed, the screen and colours. The raid's events take the panel's whole height, and Switches is only there in a raid that recorded some.
- Zooming in from the whole map is smooth: the map no longer jumps aside on the first step in, where it got bigger than the room between the menus.
- Zooming in bursts (stop, then zoom again) doesn't stutter, and zooming while following somebody doesn't shake. The map turns sharp sooner after a zoom: its close-up pictures are fetched while it zooms, then put in a few at a time.
- The replay's legend sets out each team as a block: its number down the left in the team's colour, its members one under another.
- Pressing a kill zooms out far enough to show the killer and the one killed together, following the killer.
- A kill's mark on the map is smaller and lies under the markers. Its "who ← by whom" sits above the killer when the two are close, clear of the killer's marker and name.
- A replay's trails are dotted and fainter, so they stay behind the markers.
- Markers: Settings > Markers and names > Bots' markers, and My and friends' markers. Arrow, Circle with a pointer, Chevron, Dot with a view cone, or Dot.
- Map > People and bots > Team numbers is now called Team number on markers, beside Team number by names. Both are in the replay's Settings too.
- On the replay's timeline, kills close together share a pin only when one killer made them near each other; other kills that close each keep their own pin, side by side.
- Dragging along a replay's timeline shows the pick-ups of the moments before where it stops, rising and fading as when it plays.
- ORBIT's zones (Raid > ORBIT field) are drawn where ORBIT has them, each at its own size: they were all in one spot near the middle of the map.
- Pointing at a bot, following it or picking it in the Raid list shows its ORBIT squad's goal now on the map, with a line to it, whatever the ORBIT switches; the bot's card says it too ("ORBIT goal").
- Action icons: a small badge by each bot for what it's doing this moment, as SAIN or COMET has it: pushing, falling back, reloading, healing, throwing a grenade, getting to cover. Map > People and bots > Action icons.
- Squad tactic words: over each bot while its squad carries out a COMET tactic, its part in it (Support, Flank, Rear, Crossfire, Storm...), for every squad. Map > People and bots > Squad tactic words.
- Team number by names: after the name of each player and PMC who came in with others, on the map and in the Raid list (#2). Map > People and bots > Team number by names.
- Team colours: each PMC team drawn in its own colour, the colour of its team number. Off to begin with: Map > People and bots > Team colours.
- Doors opened, shut and unlocked are said on the map where the door is, with who did it (the one nearest it), and listed in the raid's events (Doors) and the raid history's timeline. Map > People and bots > Doors on the map.
- A pick-up from an airdrop's crate says so ("from the airdrop"), on the map and in the lists.
- Loot > Filters > Prices: Flea market or Handbook, for a game played without the flea. Set for the whole server, so every page shows the same.
- Grey round a floor: while a floor of a building is shown, the rest of the map and the building's other floors are grey as well as darker, so the floor shown, in colour, stands out. Map > View > Grey round a floor.
- COMET's grenade suppression (one throws, the rest hold angles) and siege (the squad watches the ways out of the building the enemy is in) are shown like its other squad tactics: in the Raid list, the raid's events, the bot's card and over the bot. Only with a COMET that has them; without COMET, or with an older one, nothing changes.
- A floor of a building shows only where it is: on Labs, the basement no longer has the glass roof over its halls. What isn't the floor shown is dimmed like the other floors, and Map > View > Hide other floors leaves only the floor shown drawn.
- Along a replay's bar: Performance, Normal or Debug. Performance draws the same replay at most 15 times a second (markers a moment behind, far less of the computer); Debug shows what's going on under the timeline (on a phone, cut short to fit, so the bar keeps still). Debug moved there from the cog.
- A bot's level is only said where it means something: a player's, a PMC's, or a bot above level 1 (a mod such as PBT can level bots). Scavs, bosses and the rest are all level 1, so it's left out for them.
- The floor shown has one colour however it was picked; the Auto button is lit while Auto picks the floor.
- A raid's outcome fits its tile on the raid history's Overview ("Ended abruptly" was cut short).
- A replay's trails start where somebody was put down: bots the game moves in as they arrive (RUAF) no longer trail a long line from where they were held.
- The player's own colour can't turn black: a colour is kept only once picked (Firefox says black as its colour window opens), and the player is never kept black, however it was saved.
- Team numbers sit in the middle of their circles.
- The replay's side panel fills a fold as soon as it's opened (Switches, Ghost hearing, Bot objectives...), saying when there's nothing; it waited until something else was pressed.
- Beside a replay, a Settings fold: prices (flea or handbook), the switches for people and floors (team numbers and colours, action icons, tactic words, doors, how dark and grey round a floor, hiding other floors) and every colour, the same settings as the live map's menu.
- Zooming is smoother: while the map zooms its pictures are only stretched, and drawn again sharp a moment after it stops.
- Presets, a tab of the menu: All info (everything Satellite can show, with an arrow at the screen's edge for everybody off it), Standard (everybody and everything in the raid with what the mods say of the bots, without spawn points, loot spawn chances or bot plans), Minimal (everybody in the raid without what each is up to, an arrow for everybody off the screen, loot worth 50,000 ₽ or more, your quests, extracts and the airdrop) and Fair play (only what you'd know in the game: you, your friends, the kills you make, your extracts, quest places, power switches and the airdrop; no bots, no loot, no quest items, no alerts). No preset puts on what's for looking into a mod (ORBIT's and Phobos's fields, hearing circles, ghost fights). One press sets the switches of the other tabs; colours, layout and the map's view stay. The settings from before can be put back with one press. Your own presets too: the switches as they are now, saved under a name you pick, kept with the page's settings (Export and Import take them along, Reset keeps them). Reset, Export and Import settings moved here from Settings.
- The raid history's Most loot extracted counts what the raid gained you: what you got out with less what you went in with, item by item, so your kit and what's in your secure container aren't counted. Your kit's worth is said under it. Raids recorded before this count what was picked up.
- Extracts are named in the raid history as the game names them (Courtyard, not E8_yard), raids recorded before this too.
- Beside a replay, Raid events has Whole raid (to begin with) and So far: the whole raid's events of the kind picked, in order, each with its time in the raid (Tactic: every move COMET had a squad make). Pressing one goes to that moment.
- With MapVariants 1.2 or later, each mod's version of a map is kept under its own name (Interchange~manimal, bigmap~fums, bigmap~classic), not one "backport" for all, and two versions that load the same scenes are told apart by the one MapVariants loaded (LennoxP90).
- A bot ORBIT has parked is drawn as a ghost whenever ORBIT is in the game, whatever Raid > List details > ORBIT details says, and a replay always shows what SAIN, COMET and ORBIT had the bots doing. The presets leave the SAIN, ORBIT and COMET details switches as they are.
- Looking about the map while it doesn't follow the player (a replay watched from above, say), the player walking into a building doesn't open it or grey the map round it: that's only while the map follows them.
- A replay of a Fika raid recorded from its host (a headless) plays as smoothly as one played alone: the player's own reports, which come between the host's, are left out of how long the bots take from one report to the next, as on the live map.
- In a Fika raid run by a headless, the raid history has how it ended for the player (survived, extract, what they got out with).
- Pressing a tab of the menu while searching the settings puts the search away and shows that tab.
- A raid history page left open keeps to the switches it changed itself: what was changed on the live map since (a preset, say) stays.
- What a button, switch or mark says when pointed at shows at once in a box of the page's own, everywhere on both pages, not the browser's slow plain one.
- On a replay's timeline the red of a fight stops over the loot sprees' lane, and the time pointed at is shown over both.
- An extract or transit on another floor than you is drawn like loot there: fainter, with ▲ or ▼, and its floor said after its name (Stylobate Building Elevator · 3rd floor). The arrows at the screen's edge pointing to extracts give each one's name over how far it is, with ▲▼ and its floor when it's on another.
- The raid's events (Squads, ORBIT, Doors, Loot) follow Raid > Who's shown: what a bot did isn't listed while its kind is switched off, and a door is said on the map only when whoever opened it is shown.
- Left Alt + H in the game opens the raid history in the browser, as Left Alt + M opens the map (BepInEx config: "Open the raid history").
- Extracts off the screen are pointed to at its edge, as quests and people are: the extract's diamond in its colour, with how far. Map > View > Who gets an arrow > Point to extracts off screen.
- Loot is read a little at a time while a page is open (at most 1.5 ms of a frame), not all at once: on Streets that held the game up 6 to 50 ms every few seconds.
- The game plugin lets go of a raid's containers, locks, switches and doors as soon as the raid is over, not when the next one begins.
- Settings > Screen > Performance mode: the map is drawn at most 15 times a second, for a slow computer or a replay watched while playing.
- The map is drawn again only when something on it moves: a paused replay, a map with no raid and the raid history's other tabs take next to nothing of the computer's time (a paused replay of Woods went from about half of one core to 2%).
- With Raid Review installed too, the raid history says every raid is recorded twice, and how to import its raids before removing it.
- The player list at the top has every profile on the server, playing or not, so the page can be kept on one player while a friend plays.
- Only a player's kills have a ring round the body to begin with. The red ring round a PMC a bot killed is off until Corpses > "PMCs killed by bots" is turned on.
- The map can be dragged until its edge is clear of the menu, the Raid list and the bar along the top.
- The map stays where it was dragged to when a map is captured again or updated during a raid: it no longer goes back to the player and the starting zoom.
- An extract's marker is in the middle of the ground that counts as it, not where the game keeps its object: Woods' RUAF Gate was 30 m off the road.
- A MapVariants version is named once: Customs (Classic), not Customs (Customs - Classic).
- Opening the menu no longer moves the map: it stays in the middle of the screen.
- You are in the Raid list too, first, with your health and level; pressing your row follows you again.
- Tutorial-Backport's tutorial (SageSPT) is named Tutorial on the map once a map of it has been captured.
- Settings > Screen > Cursor: pick the mouse pointer. Satellite (as before), Arrow, Sharp, Small, Cartoon, Gauntlet and Large, all from Kenney's Cursor Pack (CC0), or System for the computer's own.
- Loot spawn points off the map's picture are left out: Factory's loot table has over a hundred of them, drawn as rings on nothing at the map's edge.
- The REC sign is in the status at the top ("In raid · Customs ● REC"), not over the map.
- Containers that only spawn in some raids (hidden caches, buried barrels) and quest places that trader and quest mods add (Lotus and others) are on the map now: once a page is open, the game sends where its raid's containers and quest places stand, once a raid, and the ones the map didn't have are added. Quest goals that send you to such a place get their marker.
- A colour picked in Settings > Colours in Firefox on Windows is the one kept, not black.
- An item a mod gave no name goes by its short name, else its template's own name, not its id.
- A building with a few floors has a button for each by name (Ground floor, 2nd floor, 3rd floor..., and what's underground on that map: Tunnels on Factory, Bunker on Reserve and Woods, Parking on Interchange, Underground on Ground Zero, Basement elsewhere), with Auto first. Many floors keep the arrows. Floors are counted by the building's own storey height, so a building with tall storeys has no numbers missing (Interchange's mall: Ground floor, 2nd floor, 3rd floor), no two floors share a name, and three or more levels underground are numbered (Bunker, Bunker 2, Bunker 3). The ground floor is the one you walk into from the ground outside, as the map's capture measured the ground by the walls: what's under it is underground, what's over it the 2nd floor and up. So a building on low ground (Lighthouse's water treatment, by the sea) or down a slope starts at its ground floor, a bunker under a hill (Woods) is a bunker, and a ramp or a pit by a cellar doesn't make the cellar the ground floor. Labs, the Labyrinth and Terminal are named from the level they're played on; the Icebreaker has decks. Every building has a button for each floor by name, however many (the row scrolls past what fits), and one with a single floor shows its name.
- While a floor of a building is shown, the rest of the map is darker, so the floor stands out. Settings > View > "Map round a floor" sets how dark, or not at all. Within the building, what's another floor (the ground floor round Factory's tunnels) is as dark, and the floor shown has a gold outline where it covers less than the building.
- A floor a map's capture saw under the whole map (one of Factory's has one, 15 m under the tunnels) has no button: it isn't a floor anybody walks on.
- In the Raid list, how much health somebody has left is a number by their name (in amber or red once hurt) and a clearer bar along the row. Pointed at, it says what each part of the body has left, and a player's energy and water.
- Somebody followed or in a fight is marked by a short bar inside their row in the Raid list, not by its edge.
- What somebody wears or carries counts towards what they're worth only if it can be looted, as the game has it: not a PMC's melee, an armband, a special slot's tool (the multitool and the like) or the pockets themselves. It's still listed, marked "can't be looted".
- Pressing somebody in the Raid list follows them on the map; what they wear and carry is set out from the worth beside their name.
- Somebody killed by a gas explosion is marked with an orange burst and "Gas explosion".
- Magazines a bot drops in a quick reload lie on the map until picked up, with a ring while a bot goes back for one (COMET).
- One of PBT's cheaters says what PBT made of it (its personality and its cheats) when pointed at, and in the Raid list.
- COMET squad moves that were declined, cut short or had no role assigned say so.
- Loose loot a quest wants found in raid is a hexagon with a tick (as the game marks found-in-raid items), not an F. In a container's list it has a FIR tag beside its name, and its worth stays in line with the others.
- Floors are named from where you walk in, as intended: on Lighthouse, the water treatment plant's ground floor is the Ground floor, not the Basement.
- The raid's events open on All, not Tactic (Tactic and Squads need COMET).
- The top bar fits a narrower window (a monitor on its side, a window half the screen wide): it takes a second row instead of running off the screen, and the map's buttons show only their icons.
- My keys: a locked door's whole icon shows whether you have its key (green with you, gold in your stash, grey not had), not only the small picture in it, so it can be told at any zoom.
- Item names that a mod dresses in the game's rich text (colours, bold, as ODT's Item Info does) show on the page as their plain text, without the `<color>` tags, on the map, in the lists and in raids recorded before. Loot > More > Mods' name colours (off to begin with) shows the name at the top of an item's tooltip in that mod's colour.

## 1.0.3

- In a Fika raid, the quest items and places of the friends in it show too, each saying whose quest it is, and their quests are in the Quests list. The "Friends' quests" switch turns it off.
- Loot a started quest wants found in raid is marked with an F in a colour of its own wherever it lies, whatever it's worth, and a container holding some has a ring in that colour. The "Found-in-raid needs" switch turns it off.
- The map's own `[Client Request]` lines are left out of the server window: opening the map no longer writes a line for every tile. Other requests (the game's, other mods') are logged as SPT always does, and SPT's settings aren't changed. `"server": { "quietLogs": false }` in `config.jsonc` brings the map's lines back.
- Power switches, levers and the like are on the map, green once switched (Map filters > Switches; light switches have a switch of their own). Search finds them.
- The search has tabs: All, Items, Objects, Spawns, Quests and Extracts.
- Shown live: who each bullet hit (a red flash, Map > "Hit flashes"), and ORBIT's squad objectives and field.
- What somebody picks up is written on the map where they stood, for a few seconds. Loot > "Pick-ups on the map" turns it off.
- Map > "Selected floor only" leaves out people, kills and pick-ups on other floors.
- On the map: grenades going off (Map > "Grenades"), team numbers by players and PMCs who came in together ("Team numbers"), a ring round a player who is down (Fika), and Phobos's field ("Phobos field").
- ISB's White Tusks are a kind of their own (`markers.isbWhiteTusks`). A raid a Fika headless ran says so in the list.
- Bloodhounds (the arena's fighters), mercenaries and Manimal's Combine are kinds of their own (`markers.bloodhounds`, `markers.mercenaries`, `markers.combine`).
- Raid > Who's shown is one list: each kind has Off, Area (only a rough circle) and On beside its name, in place of two lists of switches. "All as areas" sets every kind that can be one.
- ORBIT squad objectives and ghost fights start off, and pages that had them on have them off once. ORBIT rush points have a switch of their own (Map > "ORBIT rush points", off unless turned on), and each ring is named with what it's for and the squad.
- Loot > Explorer: every item on the map, once each with how many there are, from this raid or from what can spawn. Filter it by name, kind and wishlist (or one wishlist group: Tasks, Hideout, Barter, Equipment, Other), and sort it by worth, total worth, name, places or chance. Press an item to find it on the map and go to the nearest; press again for the next.
- Season maps come in add-ons of their own: a map under snow (`<map>@snow`) is shown only in Winter raids, and maps with patches of snow, late in autumn (`<map>@lateautumn`) and early in spring (`<map>@earlyspring`), only in those seasons. The map picker names them ("Customs · snow", "Customs · late autumn").
- On a season map, everything of the map itself shows: quest places, loot, containers, extracts and switches.
- The map picker on a wide screen is a short list of locations: point at one to pick its version or season map beside it. On a phone, each location is a heading with its versions under it.
- The options panel has a search box: it finds a setting in any tab by what it does, and words that go together find each other (PMC also finds players, USEC and BEAR). The × in the box or Escape clears it.
- The message at the top of the map has a × that hides it until it says something new.
- An airdrop shows on the map once it has dropped, where it lands.
- Loot spawns and containers leave out the items of an event that isn't on (Halloween's pumpkins in November), as SPT leaves them out of the raid.
- The maps' pictures are WebP: the download and every add-on are about half the size they were, and look the same. Add-ons made before this still work.

## 1.0.2

- Kills show on the map: for a few seconds, a line from the killer and a mark where they died, with who it was. Map > "Kill lines" turns it off. A killer whose kind isn't shown on the map gets no line, and the kill feed and a body's tip don't name them or say how far they were, so nothing gives away where they are. Your own kills always show.
- Bodies have a ring when a person killed them: gold for your own kills, white for another player's. Corpses > "Only my kills" shows only yours. A PMC a bot killed has a red ring (Corpses > "PMCs killed by bots"), and pointing at a body says who killed it, with corpse loot shown or not.
- The kill feed says when somebody killed themselves (their own grenade, a fall), and what did it when nobody else did. A kill's names on the map sit above its mark, clear of the body's own name.
- "Point to who's off the screen" has a switch for every kind (Map > View > "Who gets an arrow"), scavs and the rest too. PMCs, friends, bosses, Goons and airdrops are on to begin with.
- With the controls hidden (H), a faint "Show controls" button in the corner brings them back, on a phone too.
- New default colours, so no two kinds look alike: you are green, ISB special forces blue, Black Division charcoal, PMC spawns red like PMCs, and quest markers, airdrops, minefields, locked doors, corpses and a few bots have their own. Colours you picked yourself are kept.
- Pressing the map off a building that's open because it's in the middle of the screen shuts it. It opens again once the middle moves onto another building and back, or when it's pressed.
- A quest goal's markers leave the map as soon as the goal is done in the raid.
- Locked doors can show whether you have their key: bright when it's with you, gold when it's in your stash, dim when you don't have it. Turn it on under Map filters > Locked doors > "My keys" (off by default).
- Following a bot shows the floor it's on, as the map does for the player.
- Far fewer of the map's `[Client Request]` lines in the server window. The game reports over one connection that stays open, the page gets the list of games, the maps, the loot and the quests down its stream, and Better Flea's prices are asked inside the server. A game and a page open now make a few lines, not one for every report.
- `server.quietLogs` is gone from `config.jsonc`: the map makes few requests now, so there's nothing to leave out. SPT's request logging is left as SPT has it.

## 1.0.1

- Secret extracts show on the map once you've picked up their note. A new switch under Extracts, "Secret ones not found yet", shows the rest too, in purple.
- Transits to other maps show on the map, with where each one goes. Red until it opens. They have their own switch, and the server's `config.jsonc` has `markers.transits`.
- Loot > "Only my wishlist" shows only the loot on your wishlist, whatever it's worth or its kind. Quest items still show.
- UNTAR (UNTAR Go Home) and ISB Special Forces bots have their own markers and switches, as Black Division and the RUAF do. The server's `config.jsonc` has `markers.untar` and `markers.isb`. Scourge (Manimal's boss) shows as a boss, its followers as guards.
- The server window no longer fills with `[Client Request]` lines while the map is open. SPT's request lines are now left out by default; set `server.quietLogs` to `false` in `config.jsonc` to have them back (apart from the map's own).
- Buildings with a small walkable bit of roof over them now show their floor when you go in, not the roof (a few buildings on Customs, Reserve, Shoreline, Streets and Terminal). These maps were scanned again.
- Factory Classic, Factory Halloween 2026 and Labs Halloween 2026 are new add-ons. Factory's day and night maps come in one zip.

## 1.0.0

First release.
