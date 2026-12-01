HOOFPRINT HORSE FAIR 0.9.1 (beta)
The International Horse Fair - share horses with players around the world
for Horses of Hoofprint Bay
Website: https://farm.hobbyfarmers.eu/fair
=====================================================================

!!! READ THIS FIRST: BAD WORDS MEAN AN AUTOMATIC BAN !!!
--------------------------------------------------------
Every horse name, foal name, rider name and farm name is checked when
you send a horse to the fair. If one of them contains a swear word or an
insult - in ANY language, also hidden like "sh1t" or "s.h.i.t" - the
horse is refused and you are BANNED AUTOMATICALLY from the Horse Fair
and the world leaderboard (and your internet address is blocked for a
day). Please check all names BEFORE you put a horse up for sale.


WHAT IT DOES
------------
The game can already export a horse at the ferry, so it can be taken in
by another save. This mod turns that into a fair for everybody:

- SELL: at the ferry, export a horse as usual (the game pays you the
  horse's value), then open the Horse Fair and press "Send to the fair".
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
- All horses are also on the website: https://farm.hobbyfarmers.eu/fair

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
     Hoofprint Horse Fair v0.9.1 loaded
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
- the mod and game version
The server keeps your internet address with each horse to stop abuse.
Horses leave the fair after 30 days. Nothing else is sent; the mod does
not read your other saves.


SETTINGS
--------
After the first start a config file is created:
  BepInEx\config\ee.starmoto.hoofprinthorsefair.cfg

  Enabled   = true    The Horse Fair button at the ferry
  ServerUrl = https://farm.hobbyfarmers.eu
  PlayerId  = ...     Your secret ID - DO NOT share or edit it


TROUBLESHOOTING
---------------
- No "Horse Fair" button: check the BepInEx console for
  "Hoofprint Horse Fair v0.9.1 loaded" and for lines with "horse fair".
- "no connection to the Horse Fair": check your internet connection;
  the game keeps working normally.
- A horse is missing under "Sell my horses": restart the game once
  (the game writes the horse's details file on the next start).
- Works together with Hoofprint Leaderboard, Rescue Horses, Memory Book,
  Internationals, Retirement Farm, Seasons of the Bay and Paint the Bay.


CREDITS
-------
All code in this mod is original. The fair window borrows the game's
fonts, paper and buttons at runtime - no game files are included.
Bad-word lists: "List of Dirty, Naughty, Obscene and Otherwise Bad
Words" (CC BY 4.0) plus our own additions.
BepInEx is open source (LGPL-2.1): https://github.com/BepInEx/BepInEx


CHANGELOG
---------
0.9.1  Lighter: horse pictures use about 20 times less memory, at most
       3 load at once, and the mod no longer looks around when you are
       not at the ferry. Clearer message when the fair can't be
       reached.
0.9.0  First public version (beta). Please tell us how it works for you!
