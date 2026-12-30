HOOFPRINT HORSE FAIR 0.11.1 (beta)
The International Horse Fair - share horses with players around the world
for Horses of Hoofprint Bay
Website: https://farm.hobbyfarmers.eu/fair
=====================================================================

!!! READ THIS FIRST: BAD WORDS MEAN AN AUTOMATIC BAN !!!
--------------------------------------------------------
Every horse name, foal name, rider name, farm name and story is checked
when you send a horse to the fair. If one of them contains a swear word
or an insult - in ANY language, also hidden like "sh1t" or "s.h.i.t" -
or a story contains contact details (web addresses, e-mail, @names,
chat apps, phone numbers), the horse is refused and you are BANNED
AUTOMATICALLY from the Horse Fair and the world leaderboard. Please
check all names and your story BEFORE you put a horse up for sale.


WHAT IT DOES
------------
The game can already export a horse at the ferry, so it can be taken in
by another save. This mod turns that into a fair for everybody:

- SELL: at the ferry, export a horse as usual (the game pays you the
  horse's value), then open the Horse Fair and press "Send to the fair".
  "Story & challenge" lets you write the horse's story and give the new
  owner a challenge first (both optional).
- BUY: open the Horse Fair, pick a horse and press "Bring to my ferry".
  It waits at the ferry - buy it there with the game's own "Buy horse"
  for the normal price.
- A horse stays at the fair for 30 days, and EVERY farm can take it home
  once - so nobody can buy up the whole fair. Every player can take up
  to 4 horses a day.
- Search by horse or farm name; show only mares, stallions or geldings;
  sort by newest, most popular, potential, Confidence, age or price;
  hide edited horses.
- Horses with values the game can't produce (or from a save marked as
  edited on the leaderboard) get an "EDITED" badge - you decide.
- Your horses at the fair: see how many farms took them home, and take
  a horse back any time (farms that took it keep their copy).
- Changed your mind? "Remove from my ferry" sends a fair horse away
  again before you buy it.
- Past horses: a tab with all horses that were at the fair (their 30
  days are over, or the seller took them back) - only to look at.
- All horses are also on the website: https://farm.hobbyfarmers.eu/fair
  (the website only shows that a horse has a story or a challenge - the
  text itself is only in the game)
- STORIES: the seller can write up to 600 letters about the horse. The
  buyer reads it at the fair and under "My fair horses".
- CHALLENGES: the seller can tick tasks for the new owner - Confidence,
  Strength, Endurance, potential, brushing, feeding, scritches, healing,
  no injuries, rest days, training, lessons, trail rides, competition
  places, prize money, foals, semen sales, the personality test - and
  give them 1 to 365 game days (counted from the day after buying).
  Optionally "must give back": if it isn't done in time, the horse
  leaves the new owner's farm that night and goes back to the fair (the
  money paid for it is gone). The buyer reads and accepts the challenge
  before taking the horse. Press F11 in the game to see your running
  challenges; the tab "My fair horses" shows all of them.
- FEES: 5% of the horse's value when you send it to the fair, 10% on top
  of the price when you buy a fair horse at the ferry (only for Horse
  Fair horses; set them yourself in the config, 0-100%).
- REPORT: something about a horse isn't OK (story, picture, name)?
  "Report horse" in its window - after reports from a few players the
  horse waits for the admin.
- Rescue horses: with the Rescue Horses mod (1.6.0 or newer) a rescue
  horse keeps its story at the fair, with a heart badge. A horse still
  being rescued goes on as a rescue case at the farm that takes it; a
  rescued horse arrives as "rescued by <farm>". Without Rescue Horses
  it is a normal horse.
- Paint the Bay coats: a horse painted with the Paint the Bay mod keeps
  its coat at the fair ("Paint the Bay coat: ..." in the list). Buyers
  who have Paint the Bay get the same coat; without it the horse has the
  game's own colours.

Money: the seller is paid once, by the game, when exporting. Every buyer
pays the ferry's price in their own game. The fair itself has no money.


REQUIREMENTS
------------
1. Horses of Hoofprint Bay - ONLY game version 1.0.5 from Steam.
   Linux / Steam Deck: use the Windows version through Proton (the
   native Linux version can't load mods).
2. BepInEx 6 for IL2CPP games - Nexus mod #24:
   https://www.nexusmods.com/horsesofhoofprintbay/mods/24
   (tested with BepInEx 6.0.0-be.793)
   Or use the "with BepInEx" download, which contains everything.
3. An internet connection while you use the fair.


INSTALLATION - WINDOWS
----------------------
1. Install BepInEx (mod #24) by following its instructions.
   Start the game once and close it - BepInEx needs a minute on the first
   start to prepare itself (a black console window appears).
2. Extract this zip into the game folder, so that you get:
     ...\Horses of Hoofprint Bay\BepInEx\plugins\HoofprintHorseFair\HoofprintHorseFair.dll
   (Steam: right-click the game > Manage > Browse local files)
3. Start the game. The BepInEx console should show:
     Hoofprint Horse Fair v0.11.1 loaded
4. Go to town, click the ferry: the "Horse Fair" button is above
   "Export Horse".


INSTALLATION - LINUX / STEAM DECK
---------------------------------
1. Steam > right-click the game > Properties > Compatibility >
   tick "Force the use of a specific Steam Play compatibility tool" and
   choose "Proton Experimental".
2. Properties > General > Launch Options:
     WINEDLLOVERRIDES="winhttp=n,b" %command%
   (with a mod that ships version.dll too:
     WINEDLLOVERRIDES="winhttp,version=n,b" %command%  )
3. Install BepInEx (mod #24) and this mod exactly as in the Windows steps
   above. Game folder:
     ~/.local/share/Steam/steamapps/common/HorsesOfHoofprintBay/


GOOD TO KNOW
------------
- The game writes the horse's details file (.json) next to its picture
  when it starts the next time. A horse you just exported shows up under
  "Sell my horses" after a game restart.
- A horse at the fair leaves your own ferry (its files wait in
  Saves~\Mods\HoofprintHorseFair\at-the-fair). "Take back" brings it back.
- Horse notes are never shared.
- Horses from the fair keep their family tree, stats and personality.
  The game's own rules still apply at the ferry.


WHAT IS SENT (PRIVACY)
----------------------
Only when you use the fair:
- the horse's picture and details from the game's export (without notes),
  its price at the ferry
- your rider name and farm name (shown with the horse)
- a random secret ID made by this mod (in its .cfg file - DO NOT share
  it) and a farm ID worked out from your save (not your name)
- for a rescue horse (only with Rescue Horses): its story and how far
  the rescue is; for a painted horse its Paint the Bay coat packs
- the story and challenge you wrote (if any), whether a challenge you
  took was done, your reports, and the game's language (for the
  bad-word check)
- the mod and game version
The server keeps your internet address with each horse to stop abuse.
Horses leave the fair after 30 days. Nothing else is sent; the mod does
not read your other saves.


SETTINGS
--------
After the first start a config file is created:
  BepInEx\config\ee.starmoto.hoofprinthorsefair.cfg

  Enabled          = true    The Horse Fair button at the ferry
  ChallengeKey     = F11     Shows / hides your running challenges
  ServerUrl        = https://farm.hobbyfarmers.eu
  PlayerId         = ...     Your secret ID - DO NOT share or edit it
  ExportFeePercent = 5       Fee when you send a horse to the fair
  ImportFeePercent = 10      Fee when you buy a fair horse at the ferry


TROUBLESHOOTING
---------------
- No "Horse Fair" button: check the BepInEx console for
  "Hoofprint Horse Fair v0.11.1 loaded" and for lines with "horse fair".
- "no connection to the Horse Fair": check your internet connection;
  the game keeps working normally.
- A horse is missing under "Sell my horses": restart the game once
  (the game writes the horse's details file on the next start).
- Works together with Hoofprint Leaderboard, Rescue Horses (rescue
  horses keep their story), Memory Book,
  Internationals, Retirement Farm, Seasons of the Bay and Paint the Bay.


CREDITS
-------
All code in this mod is original. The fair window borrows the game's
fonts, paper and buttons at runtime - no game files are included.
Bad-word lists: "List of Dirty, Naughty, Obscene and Otherwise Bad
Words" (CC BY 4.0) plus our own additions.
BepInEx is open source (LGPL-2.1): https://github.com/BepInEx/BepInEx


TRANSLATIONS
------------
The mod follows the game's language. The texts are in
  BepInEx\plugins\HoofprintHorseFair\lang\<language>.txt
(DE.txt, FR.txt, PT-BR.txt ...). All the game's languages are included,
translated by the mod author with AI help - corrections are very
welcome, send your fixed file through the mod page. EN.txt is the
English original, Estonian.txt is for the Estonian language mod.
What players write (horse and farm names, stories) is shown as
they wrote it. A horse's notes and a challenge's result are written in
the language you play in at that moment.

CHANGELOG
---------
0.11.1 Fixed: challenges "get 1st-3rd place" could count a place that was
       too good (e.g. 1st when the results showed 6th). The place is now
       read when you press OK on the competition results, and each ride
       counts once.
       Update by overwriting the old files.
0.11.0 - The mod now speaks every language of the game (AI-assisted,
         corrections welcome): the fair window, the horses for sale, the
         stories and challenges, selling, the F11 log and the notes.
         What players write stays as they wrote it. Rescue horse titles
         match the Rescue Horses mod.
       Update by overwriting the old files.
0.10.1 Fixed: the list of horses for sale stopped after 60 horses (it
       said "189 of 189" but showed fewer). It now shows 50 at a time,
       with a "Show 50 more" button at the bottom.
       Paint the Bay: painted horses now look exactly the same at the
       buyer's - also the packs with several looks (Dapples, Brindle,
       Bend-Or, Bald Face, Sabino, Sooty...), which could get another
       look before. (A change on the fair's server: it works for every
       version of the mod, also for horses already at the fair.)
0.10.0 Stories and challenges: write a horse's story and give the new
       owner tasks (with optional "must give back"); the buyer accepts
       them before taking the horse; F11 and the tab "My fair horses"
       show the progress. Horse Fair fees (5% / 10%, settable). Report
       horse button. Safer: stricter checks of everything downloaded
       (pictures too), the mod's files are written safely, other
       players' names can't change the text formatting. Fixed: "Remove
       from my ferry" left the horse hidden at the fair and buyable at
       the ferry.
0.9.4  New tab "Past horses": every horse that was at the fair (its 30
       days are over or the seller took it back) - nice to look at,
       can't be taken any more. Also on the website.
0.9.3  Works with Paint the Bay: painted horses keep their coat at the
       fair, and the list shows "Paint the Bay coat: ..." - buyers with
       Paint the Bay get the same coat.
0.9.2  Rescue horses keep their story at the fair (with Rescue Horses
       1.6.0 or newer): a heart badge shows the story, and the farm
       that takes the horse goes on with the rescue - or gets it as
       "rescued by <farm>".
0.9.1  Lighter: horse pictures use about 20 times less memory, at most
       3 load at once, and the mod no longer looks around when you are
       not at the ferry. Clearer message when the fair can't be
       reached.
0.9.0  First public version (beta). Please tell us how it works for you!
