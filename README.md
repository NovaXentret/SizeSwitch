<p align="center"><img src="docs/icon.png" width="112" alt="SizeSwitch icon"></p>

<h1 align="center">SizeSwitch</h1>

<p align="center">Set your exact avatar height in VRChat, in feet or meters, from your PC, your phone, your Quest, or your avatar's own menu.</p>

<p align="center"><b>Idea, design direction and testing by <a href="https://github.com/NovaXentret">NovaXentret</a>. Code written with Claude, Anthropic's AI.</b></p>

<p align="center">
<img src="docs/windows-height.png" width="300" align="top" alt="The Windows app's height tab">
<img src="docs/windows-menu.png" width="300" align="top" alt="The Windows app's avatar menu tab">
<img src="docs/android.png" width="156" align="top" alt="The Android app">
</p>

## What it does

- **Any height you want.** Type it in feet or meters and the other unit fills itself in.
- **Presets**, plus your own reset height for each avatar.
- **Smooth resizing** over 0 to 10 seconds, or instant.
- **Avatar menus.** The Windows app can export a size menu for your avatar as a VRCFury prefab, with the sizes you pick, a reset button, a smooth resizing toggle and a speed dial. It uses 0 bits of synced parameters.
- **Smooth for everyone.** An optional Unity tool keeps smooth resizing looking right to other players. It uses 9 bits of synced parameters.
- **Stays in sync.** Change something in the avatar's menu and the app follows, and the other way around.

<img src="docs/avatar-menu-icons.png" width="420" alt="Icons for reset, smooth resizing and resizing speed">

## Getting started

In VRChat, turn on **Action Menu > Options > OSC > Enabled**. Heights are eye heights, the same number VRChat's own height menu shows.

### Windows

1. Download `SizeSwitch.zip` from the Releases page and unzip it.
2. Run `SizeSwitch.exe`. There's nothing to install. It isn't code-signed, so Windows may warn you: **More info > Run anyway**.

Closing the window keeps it running by the clock. Right-click its icon to quit.

If you use SteamVR, SizeSwitch asks once whether it should open with it. It then starts hidden by the clock, and stays open after SteamVR closes. You can change this with **Open with SteamVR** on the **Change my height** tab. It never starts with Windows.

### Quest and Android

There's one `SizeSwitch.apk` for both, on the Releases page. It notices when it's running on a headset and adjusts itself.

**On the Quest itself:** install the APK on the headset, for example by opening it from the headset's browser downloads or with SideQuest. It shows up in the app library under **Unknown Sources**, and finds the VRChat on that same headset by itself.

**On a phone:** install the APK (Android 8 or newer), put the phone on the same Wi-Fi as the headset, and open the app.

The phone can also control VRChat on a PC. A PC doesn't share your current height with other devices, though, so it may stay blank until your height or avatar changes.

### Updates

Both apps look for a new version on GitHub, at most about twice a day while they're open. The Windows app shows a button that opens the download page. The Android app can download and install the update itself: tap **Update now**. The first time, Android asks you to allow SizeSwitch to install apps.

The check only asks GitHub for the latest release. To turn it off, use **Check for updates** at the bottom of the Android app, or right-click the Windows app's icon by the clock.

### Adding the size menu to an avatar

You need [VRCFury](https://vrcfury.com) in the avatar's Unity project.

1. In the Windows app, open **Make an avatar menu**, name the avatar, and add sizes.
2. Click **Create Unity package** and import it into the project.
3. Drag the prefab from `Assets/SizeSwitch/<name>/` onto the avatar and upload. Quest users load the Quest version of an avatar, so that one needs the prefab too.
4. If you've uploaded this avatar before, wear it and use **Options > OSC > Reset Config** once in VRChat.

The menu only works while SizeSwitch is running on your PC or phone.

### Making smooth resizing look right to other players

On its own, smooth resizing only looks smooth to you. VRChat sends your size to other players less often than your movement, so they see you sink into the floor or float until your size catches up. The smooth sync tool fixes that.

1. In the Windows app's **Make an avatar menu** tab, turn on **Smooth for other players too** before you create the package. If you already have a menu, click **Save only that tool** instead.
2. Import the package and wait for Unity to finish loading.
3. Click your avatar in the Hierarchy and choose **Tools > SizeSwitch > Add smooth sync to avatar**. Do this once for each avatar, including the Quest version, then upload.

- It needs VRCFury and a humanoid avatar, and uses 9 bits of synced parameters.
- It works from 1/16 to 16 times the avatar's normal size.
- From the start of a resize until about 4 seconds after it ends, other players won't see your hips move up or down, so crouching or sitting looks off until then.
- Leave `World Size` where it is in `Assets/SizeSwitch/Smooth Sync`. The tool needs it, and it doesn't go on the avatar.
- To remove it, delete **SizeSwitch Smooth Sync** from the avatar and upload again.

## If something doesn't work

- **The menu buttons do nothing.** Use **Reset Config**, then switch to another avatar and back. If that doesn't help, restart VRChat.
- **Other players see you sink or float while resizing.** Add the smooth sync tool to the avatar, as described above.
- **"Scaling is off here".** The world has turned avatar scaling off, and SizeSwitch can't override that.
- **The phone can't find VRChat.** Check that both are on the same Wi-Fi and that it isn't a guest network. You can also enter the headset's IP address.

## Building it yourself

**Windows app:** install the .NET SDK (8 or newer), then:

```
cd windows
dotnet build -c Release
```

**Android app** (on Linux):

```
cd android
./get-tools.sh
KEY=/path/to/key.jks KEYPASS=yourpassword ./build.sh
```

## License

Free for personal and other noncommercial use under the [PolyForm Noncommercial License 1.0.0](LICENSE.md). You can use it, change it and share it, but you can't sell it or use its code in a paid project. If you share it, keep the [NOTICE](NOTICE) line with it.

**Menus on avatars are fine, even paid ones.** You can put a menu exported with SizeSwitch on any avatar, including ones you sell or make on commission. The [NOTICE](NOTICE) file has the exact wording. Buyers can download SizeSwitch here for free to use the menu.

The Windows app includes MeaMod.DNS (MIT License) and Valve's OpenVR library (BSD 3-Clause License); see [THIRD-PARTY.md](THIRD-PARTY.md).

SizeSwitch is a fan-made tool and isn't affiliated with or endorsed by VRChat or VRCFury.
