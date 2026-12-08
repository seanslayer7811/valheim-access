# Valheim Access

Speaks the Valheim menus through NVDA and makes them usable from the keyboard. Version 0.2 covers the menus only:
- the start screen: main menu, character selection, new character, world selection, new world, the server list (Join Game), credits, cinematics,
- Settings, every tab,
- dialogs and popups (yes/no questions, warnings, text entry),
- the in-game menu (Escape during play),
- the inventory, containers, crafting and upgrading, skills, the compendium, the trader, text windows (runestones, signs), and the game's messages.

Gameplay (moving around, the map, building) is not covered yet.

None of the in-game screens (inventory and after) have been tried in the game yet.

Checked in the game so far:
- Main menu, cinematics list, character selection, new world (typing the name), world panel, Join Game and its server list.
- Settings: all six tabs, checkboxes, sliders, dropdowns (open, pick, Escape), steppers, descriptions, key binding labels, Back.

Not checked yet:
- The in-game menu, popups and yes/no dialogs (removing a character or world, quitting). The mod handles them the same way, but they haven't been tried.
- Making a new character, actually rebinding a key, connecting to a server.

## Keys

- **Up / Down**: previous or next item. The list wraps. **Tab / Shift+Tab** do the same. **Home / End**: first or last item.
- **Enter or Space**: press the item: click a button, tick a checkbox, open a dropdown, start typing in a text field.
- **Left / Right**:
  - sliders: change the value (hold **Shift** for bigger steps),
  - dropdowns: previous or next choice without opening the list,
  - choices with arrows, like Language and Graphics preset: previous or next choice,
  - character selection: previous or next character,
  - new character: hair and beard style ("Hair, No Hair, choice", then "Castellan").
- **Page Up / Page Down**: previous or next tab (Settings tabs, Start Game / Join Game, the server list tabs). The tab name is said, then the first item on it.
- **Escape**: the game's own Back. With a dropdown list open, Escape closes only the list, unchanged.
- **F1**: the item's description, the text the game shows when the mouse rests on it ("Auto-run. After triggering sprint, the character will continue sprinting...").
- **F2**: read all the text on the screen.
- **F3**: say the screen name and the current item again.
- **Ctrl+F12**: write what the mod sees to the log (for fixing problems).

### Dropdowns

Enter opens the list on the current choice. Up and Down move through it, Enter picks one and returns to the dropdown with its new value, Escape closes it unchanged.

### Typing

Enter on a text field starts typing. Each letter is spoken, and Backspace says what was deleted. Password fields say "star". Up, Down or Tab leaves the field and moves on; Enter or Escape also leaves it, as the game decides.

### Key bindings (Settings, Keyboard & Mouse)

Each binding is read as "Attack, Mouse-1, button". Enter on one asks the game for a new key: the mod says "Press the new key" and stays quiet until you have pressed it.

## Join Game

- Page Down from Start Game (or the bumper) opens Join Game. Its tabs (Favorite, Recent, Friends, Community) come first, then the servers.
- Each server reads what the list shows in text and icons: "Seanslayer, online, 0 of 10 players, password, version 1.0.21", plus crossplay, player versus player and world modifiers when shown. "Online", "offline" or "checking" is the status icon; "password" is the lock icon.
- Moving onto a server selects it, as with a controller. **Enter** on a server connects to it. The Connect button does the same; with no server selected it says "Select a server first".
- "Filter servers" is a text field to narrow the list; "Add server" asks for a "Server address".
- You hear "Connecting", then, for a server with a password: "Server password. Type the password, then press Enter". You are already in the field: type it (each character says "star") and press Enter. If the field ever loses focus, the mod puts it back so typing goes in.
- A failed connection reads its message and an OK button.

## Inventory (Tab in the game)

The inventory screen has sections, the same ones the gamepad uses: your **inventory**, the **container** (a chest, when one is open), **character** (armor, weight, Skills, Compendium, Trophies, PvP) and **crafting**. Only the section you are in is listed.

- **Page Up / Page Down**: previous or next section. Its name is said, then the item you were last on there. Entering the inventory also says armor and weight.
- **F2**: armor, weight, the open container's weight, and what you are holding.
- **Tab**, **E** or **Escape** close the inventory, as in the game.

On a slot of your inventory or a container:
- **Arrow keys**: move around the grid. Each slot says the item, amount, quality, durability, "equipped" and "can't teleport" where they apply, then where it is: "hotbar 3" for the top row of your inventory (the 1 to 8 keys), else "row 2, column 5". An empty slot is "Empty". At the edge you hear "Start of row", "End of row"; Up from the top row and Down from the bottom row leave the grid for the buttons above or below it.
- **Home / End**: first or last slot of the row.
- **Enter**: pick up the item ("Holding Wood, 30"), then Enter on another slot puts it there ("Placed Wood", "Stacked Wood", "Placed Wood, swapped with Stone"). **Escape** while holding puts it back.
- **Shift+Enter**: split a stack. A dialog opens with an amount slider (Left / Right), OK and Cancel; after OK you are holding the split part.
- **Ctrl+Enter**: move the whole stack to the open container, or from the container to your inventory.
- **Space**: use or equip, like a right click: eat food, equip or unequip a weapon or armor. The slot is read again after.
- **Delete**: drop the stack on the ground.
- **F1**: the item's full description and stats.

Crafting:
- The recipes are a list. Moving onto a recipe selects it and reads its name, whether you can craft it, a crafting station level it still needs, and its materials: "Club, can craft. Needs Wood 6, have 30".
- **Enter** on a recipe crafts it (or upgrades, in the Upgrade tab). You hear "Crafting", then "Crafted Club" when it is done. If it can't be crafted, the reason is said.
- **F1** on a recipe adds the item's description and stats.
- The Craft and Upgrade tabs, the Craft button and Repair are ordinary buttons in the list.
- With the CraftSearch mod: "Search recipes" is a text field (Enter, type, then Down to the results). Its category buttons (All, Weapons, Armor, Consumables, Construction, Other) filter the list. "Less" and "More" change the quantity and say it; "Create" crafts that many.
- After crafting, the list is rebuilt; the focus stays on the recipe you were on.
- With a gamepad, moving through the recipes, the trader's items and the compendium speaks each entry too.
- Controller in the crafting section: switching to it says "Crafting, 23 recipes" and the selected recipe; up and down move through the recipes; **A** crafts ("Crafting Club", then "Crafted Club"); **X** opens CraftSearch's search box ("Editing Search recipes"). Type the search on the keyboard: each letter is read, and after a short pause the number of matching recipes ("4 recipes").

The character section's buttons: Compendium, Skills, Trophies, Achievements, Player versus player. "Drop held item" appears only while you hold something.

Other screens:
- **Skills** (character section): each skill says its level, any bonus, and the percent to the next level. F1 gives the skill's description.
- **Compendium**: moving onto a topic selects it; **Enter** or **F1** reads its text.
- **Trader**: the screen says your coins. Each item says its price and "can't afford" when that's so. **Enter** on an item buys it. Sell is a button.
- **Trophies**: F2 reads the trophy texts. They aren't a list of items yet.
- Runestones, signs, the raven's hints and other text windows are read when they open.
- The game's messages are read without cutting off what is being said: pickups ("Wood x3"), "Inventory full", new recipes, biomes found.

## Controller

The menus work with a controller too. The game moves the selection itself (d-pad or left stick, A to press, B to go back, bumpers to switch tabs and inventory sections), and the mod speaks what it lands on.
- Changing a slider, checkbox, dropdown or choice says the new value, with the controller or the keyboard.
- In the inventory, picking up, placing, swapping, moving to a chest, dropping, and using items are announced the same way as with the keyboard.
- Moving through recipes, the trader's items and the compendium speaks each entry. Switching to the crafting section with the bumpers says the section and the selected recipe.
- The mod switches between keyboard and controller by itself: whichever you pressed last. A stick resting off-centre (drift) or a trigger doesn't count as using the controller.
- Switching tabs with the bumpers (Start Game / Join Game, the server list, Settings) says the tab's name.
- With a controller the mod never moves the game's selection itself, so A always presses what the game has selected.
- When a screen opens, the controller starts where the game puts it (Start on character selection, the first entry of a menu). The mod never starts a screen, or remembers your place, on a Remove, Delete, Quit, Log out, Reset or Drop button, with the controller or the keyboard.

### Character keeps moving after you let go of the stick

That is a stick that doesn't spring back to the centre (drift). The log of this controller showed the left stick resting at exactly 60 percent forward for 10 seconds with nobody touching it. Two things in the mod handle it:
- **Resting point**: reading the controller directly (outside the game) showed this controller's left stick resting at 52 percent forward with nobody touching it, while the right stick rests at the centre, and the log shows it creeping slowly (10 percent to 50 percent over a minute) after being let go.
  - The moment a stick drops back quickly from a push, it counts as let go: centred at once, wherever it stops. The character no longer walks on while it settles.
  - Where it stops is its resting point: readings within 18 percent of it count as centred. If the stick then creeps, the resting point creeps with it; a real push is far faster and gets away from it.
  - A push is measured from the resting point, so with a stick resting forward, pushing right goes right, not forward and right, and a full push still reaches full speed.
  - A stick sitting frozen partway for a bit over a second is treated the same way, even without a release seen.
  - This covers walking, the camera, and every menu: the game's menus read the stick as "stick up / down / left / right" buttons (the recipe list, the inventory grid), and those now come from the corrected stick too. Before, a resting stick held "up" for ever: the recipe list scrolled by itself and the inventory jumped to the Character and Crafting sections on opening.
  - Once the stick rests at the true centre for 2 seconds, the resting point is forgotten. Easing off a full push to walk slowly counts as letting go; push again to move.
  - Setting: `IgnoreStuckStick`. The log says `STICK ... let go`, `settled at`, or `sits still at`.
- **Dead zone**: the game ignores the first 20 percent of a stick's travel; the mod ignores another 15 percent on top. Setting: `ExtraStickDeadzone`.

Both settings are in `BepInEx\config\valheimaccess.screenreader.cfg` in the mod manager profile; change them with the game closed.

A test with a virtual controller is built in: with a character in a world, create an empty file `stick-test.txt` in `%LOCALAPPDATA%\Valheim Access`. Within a second a virtual controller pushes fully forward for 1.5 seconds, then lets go but stays at 55 percent for 3 seconds, then centres. The log lines starting `TEST` show what the game reads and how fast the character moves at each moment.

The log helps to tell: `CONTROLLERS` lists the controllers the game sees, `STICK` is written every 5 seconds while a stick isn't centred, and `AUTORUN on` when the game's auto-run (Q on the keyboard) is what keeps you going.

## Build menu (hammer, hoe, cultivator)

Opening the build menu (right mouse button or the controller's build button, with the hammer out) says "Build menu" and the selected piece.
- Pieces are icons on screen; each is read by name, then "upgrade" or "favorite" when marked, then "needs a Workbench nearby" when its station is missing, otherwise "can build" or "missing materials", then its materials and its place among the pieces: "Wood Wall, can build. Needs Wood 2, have 13, 9 of 400". Categories count among the categories.
- Categories (All, Misc, Crafting, Building, Furniture...) are read as "Crafting, category, selected"; Enter or A picks one and the piece list changes.
- "Search pieces" is a text field; type, and after a pause you hear how many pieces match.
- **F1** on a piece adds its description.
- Choosing a piece (Enter or A) closes the menu and says "Selected Workbench".
- While placing, the game colours the preview green or red. The mod says "Can place here", or "Can't place" and why (blocked, needs more space, no build zone, needs its crafting station nearby...), each time that changes and holds for a moment. The game's own "Invalid placement" when you try anyway is still spoken too.

## Crosshair (in the world)

What the game shows next to the crosshair is read when you look at something: "Wood. E: Pick up", "Beech. Chop" , "Workbench. E: Use". With a controller the button is named instead ("A: Pick up").
- Only that on-screen text is read, so you hear exactly what a sighted player sees, nothing more.
- Something new under the crosshair is said at once. When the text of the same thing changes in words ("Fermenting" → "Ready"), it is said again; a counter or timer that only ticks ("Ready in 5 minutes") is not repeated.
- Nothing is said when the crosshair moves onto empty ground, or while the inventory, a menu or the map is open.
- The log keeps each raw text as `HOVER raw:`, to fix any odd wording.

## Hotbar (in the world)

- Cycling the hotbar with the controller says the slot and what's in it: "Hotbar 3, Stone Axe, durability 100 percent, equipped", or "Hotbar 3, empty". With nothing on the hotbar: "Hotbar is empty". (The game's hotbar only reaches to your rightmost hotbar item.)
- Using a hotbar slot (1 to 8 on the keyboard, or the controller's use button) says the result: "Stone Axe, equipped", "not equipped", or "Used Raspberries" for food.

## What is spoken

- The screen name when it changes (from the game's own title for panels the mod doesn't know by name), then the item: its label, its value, its role, "unavailable" when the game greys it out, and its position ("3 of 10").
- Dialogs read their message first.
- Character selection says the character's name.
- Clicking an item with the mouse, or moving with a gamepad, speaks the item the game selects. Just moving the mouse does not: the game moves the pointer by itself.
- The mod decides keyboard or gamepad from the device you last pressed something on, not from the game's setting.

## Install

The mod is a BepInEx plugin. It is installed into the Thunderstore Mod Manager profile **Default** for Valheim, which already has BepInExPack Valheim.

- `dotnet build -c Release` builds `build\ValheimAccess.dll` (.NET SDK 6 or newer; the game's own DLLs are referenced from the Steam folder).
- Close the game, then run `powershell -ExecutionPolicy Bypass -File install.ps1`. It copies `ValheimAccess.dll` and `nvda\nvdaControllerClient.dll` (64-bit) to `BepInEx\plugins\ValheimAccess` in the profile. `-Profile <name>` picks another profile, `-Uninstall` removes the mod.
- Start the game from the mod manager ("Start modded"), or with `launch.ps1`, which starts it the same way. Steam must be running.
- You hear "Valheim Access loaded" while the game starts.

## Files

- Log: `%LOCALAPPDATA%\Valheim Access\valheimaccess.log`. The two previous sessions are kept as `-previous` and `-previous2`.
  - `SPOKEN` is everything said. `SCREEN` records screen changes, `ACTIVATE` what was pressed, `KEY` the keys the mod saw.
  - `DUMP` (Ctrl+F12) lists every item with what it reads, then the screen's object tree.

## How it works

- Every frame the mod lists the Unity UI controls (`Selectable`) that are active, visible and interactable. The game's `UIGroupHandler` makes covered panels non-interactable through their `CanvasGroup`, so the list is always the panel in front. An open dropdown list takes over the list.
- Order is top to bottom, left to right on screen, but controls in the same layout group (the main menu column, a row of buttons) stay together. Items in a scroll list are scrolled into view when focused.
- Labels: a control's own text; for sliders their `Label` child (the `Value` child is the value); for dropdowns, text fields and steppers the caption beside them in the same row; for a key binding the action name in its row. Screen names come from the game's panels (`FejdStartup`, `Menu`, `Settings`, `UnifiedPopup`, `TextInput`).
- Keys are read from the Input System (`Keyboard.current`). Keys the mod uses in a menu are hidden from the game by a Harmony prefix on `ZInput.TryGetKeyStateLowLevel` (the public `ZInput.GetKeyDown` is small enough to be inlined into the game's code, so patching it alone does not work). The UI input module's own arrow navigation is switched off (`EventSystem.sendNavigationEvents`) while the mod drives a menu with the keyboard; with a gamepad everything is left to the game.
- Pressing an item sends Unity's submit event to it, exactly what the game's own Enter or gamepad A does.
- Setting descriptions come from `SettingsTooltip.m_topicId` / `m_textId` and `UITooltip`.
- The mod changes no game files and sends nothing over the network.

## Tools

- `tools\keys.ps1 Down Down Enter "ctrl+F12"` types keys into the running game and prints what the mod logged. Used for testing.
- `analysis\` holds decompiled game code (ilspycmd) for reference. It is not part of the build.
