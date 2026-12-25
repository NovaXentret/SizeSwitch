SIZESWITCH
Sets your exact VRChat avatar height, in feet or meters.

FIRST RUN
1. Unzip, then run SizeSwitch.exe. There is nothing to install.
   It isn't code-signed, so Windows may show a warning: More info > Run anyway.
   If Windows Firewall asks, allow private networks (used to find VRChat on this PC).
2. In VRChat: Action Menu > Options > OSC > Enabled.

Heights are EYE heights, the same number VRChat's own height menu shows.

YOUR OWN DEFAULT HEIGHT
While wearing an avatar, type a height and click "Set as default". Reset goes there from then on,
both in the app and in the avatar's menu. It's saved separately for each avatar, on this PC.
VRChat's own Reset Height still goes to the avatar's original size.

ADDING A SIZE MENU TO AN AVATAR (needs VRCFury)
1. Open the "Make an avatar menu" tab, name the avatar, and add the sizes you want.
2. Click "Create Unity package" and save it.
3. With the avatar's Unity project open, double-click the package and import it.
4. Drag the prefab from Assets/SizeSwitch/<name>/ onto your avatar, then upload.
   To rename or move the menu, change Prefix under Menu on the prefab in your scene.
5. If the buttons do nothing in VRChat, use Action Menu > Options > OSC > Reset Config once.

SMOOTH RESIZING FOR OTHER PLAYERS
On its own, smooth resizing only looks smooth to you. Others see you sink or float until your size
catches up. To fix that, add the smooth sync tool to your avatar (needs VRCFury, uses 9 synced bits):
1. Turn on "Smooth for other players too" before creating the package. If you already have a menu,
   click "Save only that tool" instead.
2. Import the package and wait for Unity to finish loading.
3. Click your avatar in the Hierarchy, then choose Tools > SizeSwitch > Add smooth sync to avatar.
   Do this once for each avatar, including the Quest version, then upload.
Leave "World Size" in the project. It doesn't go on the avatar.
Until about 4 seconds after a resize, others won't see you crouch or sit properly.
To remove it, delete "SizeSwitch Smooth Sync" from the avatar and upload again.

OPENING WITH STEAMVR
If you have SteamVR, SizeSwitch asks once whether to open with it. It starts hidden by the clock and stays
open after SteamVR closes. Change it with "Open with SteamVR" on the "Change my height" tab.
It never starts with Windows.

UPDATES
SizeSwitch looks for a new version on GitHub when it starts and every 12 hours, and shows a button if there is one.
To turn that off, right-click its icon by the clock and untick "Check for updates".

FIXING A MENU
Select a size and click Edit (or double-click it), fix it, then create the package again.
"Open..." loads a saved menu back into the list. It takes a Unity package made by SizeSwitch,
or the small .txt backup file saved next to it. You can also edit the .txt by hand.
Keep the avatar name the same so the new import updates the old menu.

GOOD TO KNOW
Closing the window keeps SizeSwitch running by the clock. Click its icon to open it, right-click to quit.
Turn off "Keep running when closed" if you'd rather have X quit it.
Keep SizeSwitch.exe running while you play. The menu buttons tell it which size to set.
The Smooth resizing toggle on the avatar and the switch in the app always match. Change either one.
The Resizing speed dial runs from 0 to 10 seconds and matches the app too. VRChat shows it as a
percentage: 20% is 2 seconds, and 0% is instant.
The menu uses 0 bits of synced parameter memory. The optional smooth sync tool uses 9.
Exporting again with the same avatar name updates the old menu in place.
Worlds that turn off avatar scaling will still block it.

Idea, design direction and testing by NovaXentret. Code written with Claude, Anthropic's AI.
Source code: https://github.com/NovaXentret/SizeSwitch
Exported menus can go on any avatar, including paid ones. See NOTICE.
Free for noncommercial use; see LICENSE.md and THIRD-PARTY.md.
