<p align="center">
  <img src="assets/logo/logo-256.png" width="76" alt="">
</p>

<h1 align="center">IslandBar Lite</h1>

<p align="center">
  Control your music, find screenshots and check off tasks from the bar at the top of your Windows 11 desktop.
</p>

<p align="center">
  <a href="https://github.com/LKDM7/IslandBar-Lite/releases/latest/download/IslandBar-Lite-Setup.exe"><strong>Download for Windows x64</strong></a> ·
  <a href="#shortcuts">Shortcuts</a> ·
  <a href="README.md">Français</a>
</p>

<p align="center">
  <picture>
    <source media="(prefers-reduced-motion: reduce)" srcset="assets/demo/home-en.png">
    <img src="assets/demo/home-en.gif" width="460" alt="The volume rises from 32% to 72%. Playback pauses and resumes, then the bar collapses to show the current track and notification count.">
  </picture>
</p>
<p align="center"><em>IslandBar Lite demos use sample data</em></p>

## Install

Download [IslandBar-Lite-Setup.exe](https://github.com/LKDM7/IslandBar-Lite/releases/latest) from GitHub and run it on **Windows 11 x64**. The installer includes .NET and runs without administrator privileges. It is unsigned. Setup lets you start the bar with Windows.

Press **Ctrl + Alt** plus the key to the left of **1** to open or close the panel. Use **Tab** or **Shift + Tab** to switch tabs. On the compact bar, scroll to change the player volume or middle-click to pause and resume.

Hide either tab under **Settings → Modules**. Turn both off to return to the compact layout with the player, mixer and notifications.

To keep the Windows taskbar visible, right-click IslandBar and turn off **System → Automatically hide the taskbar**. Windows keeps this setting after you quit Lite. [Release notes for 1.11.0 in French](releases/v1.11.0.md).

## Gather files on the Shelf

Drop a folder, a document or an image on the bar. Use **Drag all** to drop them into another app together. The 30 most recent screenshots saved by Windows appear below your files.

<p align="center">
  <picture>
    <source media="(prefers-reduced-motion: reduce)" srcset="assets/demo/shelf-en.png">
    <img src="assets/demo/shelf-en.gif" width="460" alt="A folder, document and image appear on the Shelf, followed by a new screenshot of the checklist.">
  </picture>
</p>

**Remove all** clears the file list and leaves the originals in place. Under **Screenshots**, **Delete all** moves the images to the Recycle Bin after confirmation.

## Make a checklist in Notepad

Type a task and select **Checkbox**. Press **Enter** to add the next task, then click a box to check it off. Notepad saves the note on your PC one second after you stop typing. Use **Copy all** to put the list on the clipboard.

<p align="center">
  <picture>
    <source media="(prefers-reduced-motion: reduce)" srcset="assets/demo/memo-en.png">
    <img src="assets/demo/memo-en.gif" width="460" alt="Three tasks are added for a presentation and the first two are checked off.">
  </picture>
</p>

## Save an audio profile

On **Home**, open **Mixer** below the player. Set each app’s volume, select **+ Profile**, type a name and press **Enter**. Select the profile later to restore levels for open apps. The system volume stays unchanged.

<p align="center">
  <picture>
    <source media="(prefers-reduced-motion: reduce)" srcset="assets/demo/mix-en.png">
    <img src="assets/demo/mix-en.gif" width="460" alt="Studio drops to 30%, the browser is muted and the Editing profile is saved.">
  </picture>
</p>

## Settings and features

[Shortcuts](#shortcuts) · [Scripts](#notifications-from-a-script) · [Build](#build-from-source) · [Privacy](#privacy) · [Known limits](#known-limits)

<details>
<summary><strong>Appearance, animations and audio profiles</strong></summary>

Open **Settings → Appearance and shortcuts** to choose a tint, follow the album artwork, switch on frosted glass, adjust opacity, corners and animations, or show the island on all displays. The ultra-compact view expands on hover. You can change the global shortcut and media keys independently of the appearance. On the closed bar, scroll for volume, Shift + scroll to change tracks or middle-click to play and pause.

Click an empty area at the top of the panel to collapse it. The bar animates changes to titles and cover art. Progress follows playback speed, and notifications and settings have smoother transitions.

In **Mixer**, set app volumes and mute switches, then click **+ Profile**. Type a name and press Enter. Click the saved name to apply the settings to currently available apps, matched by process name. Click again after opening another app. Master volume and output device stay unchanged. Save under the same name and confirm to update a profile. Click **×** twice to delete it.

Island transitions follow elapsed time between frames and respect both the Windows animation preference and the **Animations** setting in Studio.

</details>

<details>
<summary><strong>Notifications, music, displays and updates</strong></summary>

- **Shelf**. Drop files or folders onto the bar and drag them into other apps. Only the paths are saved in `shelf.txt` (up to 48 items). The shelf also shows the 30 latest screenshots from your Windows screenshots folder. Click one to open it in your default viewer.
- **Notepad**. Write notes and checklists. Text is saved automatically in `notes.txt`.
- **Settings › Modules**. Switch either tab on or off. Files in `%APPDATA%\IslandBar` are shared with the full version and kept when a tab is hidden. Module switches apply to Lite only.
- **Music:** title, cover art, animated equalizer, play/pause, previous and next track. The progress bar is clickable if the player allows it, and takes the color of the cover art, like the equalizer. On hover, the progress and volume bars preview the value before you click. It follows any player that publishes its media controls to Windows, such as a browser. Clicking the cover art brings the player to the front and, in a browser, selects the tab that is playing.
- **Notifications:** every app by default (Discord, WhatsApp, Teams, mail...). The settings let you remove the ones you don't want. Author, message and image stay on screen for 5 seconds. The number of unread notifications stays visible on the bar. Several messages from the same person fit on one line, for example "Alice (3)". Cleared or opened from the island, a notification also leaves the Windows notification center. Opening the app yourself marks it as read, unless it arrived while the app was already in front of you.
- **Notifications from your scripts:** `IslandBar.exe --notify "Build finished"` shows your own message. See [Notifications from a script](#notifications-from-a-script).
- **Microphone and camera:** an orange dot for the microphone and a green dot for the camera appear when an app uses them, as on an iPhone. The app's name shows when you hover over the bar.
- **Jump to the channel:** clicking a Discord notification opens its channel or private conversation. For any other app, the click opens the app.
- **Per-app volume:** the slider only affects the app that is playing, not the PC's overall sound.
- **Audio output:** switch from headphones to speakers from the panel. Unlike the volume, this choice applies to the whole PC.
- **Mixer:** the Mixer line, under the music, unfolds the volume of every app with sound open (Chrome, Discord, a game...), with its icon and a button to mute it. Apps playing right now come first, and the sound each one is making at that moment shows in green inside its gauge. The list is read each time it opens; the PC's overall volume is never touched.
- **Do not disturb:** during a full-screen game, video or presentation, or on request from the settings, notifications are no longer shown. They are kept and come back in the badge afterwards. To keep them during games, untick "In full screen" in Settings › Do not disturb.
- **Screen choice:** with several screens, the settings let you pick the one that shows the bar.
- **Movable bar:** hold the click on the bar, or on the panel background, then drag it. Its position is kept, and in the lower half of the screen the panel opens upward. Dropped against the left or right edge, it stands upright (or stays horizontal with the "Horizontal bar on the sides" setting), and the bubble and the panel open inward, at the height where you dropped it. To put it back at the top center, drop it near that spot or pick its screen in the settings.
- **Updates:** IslandBar Lite looks for new versions in the Releases and tells you with a notification. One click installs it and restarts it. To check right away: Settings › Check for updates.
- **Out of the way:** with nothing to show, the bar is invisible and clicks go through it. It never takes the focus unless you open it.
- **Languages** · IslandBar Lite checks the Windows display language at startup. All variants of French use the French interface. Other languages use English. Restart IslandBar Lite after a Windows display language change takes effect.

</details>

To uninstall IslandBar Lite, go to **Windows Settings → Apps**. Uninstalling also deletes the Discord token.

## Shortcuts

`Ctrl + Alt + ²` opens or closes the panel. The key is the one to the left of `1`, whatever your keyboard layout (`` ` `` on a US keyboard).

| Key | Action |
|---|---|
| `Tab` / `Shift + Tab` | Next / previous tab |
| `Space` | Play / pause |
| `←` `→` | Previous / next track |
| `↑` `↓` | App volume, in 5% steps |
| `S` | Open the list of audio outputs |
| `Enter` | Open the latest notification from Home |
| `Delete` | Clear notifications from Home |
| `Esc` | Close the panel |

When the bar is visible, a click opens it too. The gear in the panel, or a right click on the bar, opens Studio, notification and system settings. An app appears there after its first notification. All these choices are saved.

## Notifications from a script

While IslandBar Lite is running, any script can send it a message:

```powershell
& "$env:LOCALAPPDATA\Programs\IslandBar\IslandBar.exe" --notify "Build finished"
```

The message appears like a notification, up to 300 characters. The exit code is 0 if the message went through and 1 if IslandBar Lite isn't running. Only your Windows account can write to the bar.

To show a picture instead of the IslandBar Lite logo, add `--icon` right after `--notify`, followed by a PNG or JPG stored on your PC (not on a network share):

```powershell
& "$env:LOCALAPPDATA\Programs\IslandBar\IslandBar.exe" --notify --icon "C:\Images\build.png" "Build finished"
```

## Build from source

You need Windows 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/LKDM7/IslandBar-Lite.git
cd IslandBar-Lite
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o app
.\app\IslandBar.exe
```

To check the internal logic (0 = OK):

```powershell
dotnet run --project tests; $LASTEXITCODE
```

### Build the installer

You need [Inno Setup 6](https://jrsoftware.org/isinfo.php) on top of the SDK.

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -o dist
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" installer\IslandBar.iss
```

The result is `installer\Output\IslandBar-Lite-Setup.exe`.

### Start IslandBar Lite with Windows

The installer offers this. Without it:

```powershell
$exe = (Resolve-Path .\app\IslandBar.exe).Path
$t = New-ScheduledTaskTrigger -AtLogOn -User ([Security.Principal.WindowsIdentity]::GetCurrent().Name); $t.Delay = 'PT10S'
Register-ScheduledTask -TaskName IslandBar -Force -Action (New-ScheduledTaskAction -Execute $exe) -Trigger $t -Settings (New-ScheduledTaskSettingsSet -ExecutionTimeLimit 0 -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries)
```

### Windows banners

For the apps ticked in the settings, IslandBar Lite turns the Windows banner off while it runs, to avoid a double notification. It restores it when it closes or is uninstalled. A banner you had already turned off in Windows stays off.

## Discord connection

No connection is needed to open the right channel from a recent notification. A click replays the Windows click on the notification: Discord opens the channel itself, with no account to connect and nothing to configure. Discord closes its notification after a few seconds (still valid at 11 s, no longer at 20 s when tested). After that, the click simply opens Discord.

To find the channel of an older notification, IslandBar Lite can also use Discord's local API, because Windows notifications don't contain the channel ID. On first launch, Discord then asks for an authorization to accept once. If you decline it, IslandBar Lite doesn't ask again: delete `%APPDATA%\IslandBar\discord.off` to be asked on the next launch.

The connection goes through the Discord application set by `ClientId` in `DiscordRpc.cs`, in **Public Client** mode, with the redirect `http://127.0.0.1`. No secret is needed.

Discord restricts this API to the testers of an unapproved application. It stays optional. To use it on another account, you must either be added as a tester or create your own application and replace `ClientId`.

## Privacy

- Notes are stored in plain text in `%APPDATA%\IslandBar\notes.txt` and pinned paths in `shelf.txt` until you edit or remove them. Hiding a tab keeps its data. Screenshot thumbnails stay in memory during the session. IslandBar does not send notes or screenshots to GitHub or Discord.

- Only two services are contacted: `discord.com`, to get and renew the connection token, and GitHub, to look for updates every 6 hours and download them. No notification and no app name is sent to them.
- An update is only installed after a click, and only if its SHA-256 hash matches the one published on GitHub.
- IslandBar Lite never opens the microphone or the camera: it only asks Windows which apps are using them. It receives neither sound nor image, and records nothing about this use.
- When you click the cover art, IslandBar Lite reads the browser's tab titles to find the one playing. They are neither saved nor sent anywhere.
- Notifications stay in memory and disappear when the app closes. Only those from ticked apps are shown.
- The list of apps seen and your choices are saved in `%APPDATA%\IslandBar\settings.json`.
- The token is encrypted with your Windows account in `%APPDATA%\IslandBar\discord.token`.
- The Windows notification database is only read to get profile pictures and the tag used to replay the click. Only local files are opened.

## Known limits

- Chrome has a single volume for all its tabs, so the slider affects them all.
- The volume row doesn't appear if the playing app isn't recognized, which can happen with Firefox or some Microsoft Store apps.
- The bar cannot cover exclusive full-screen games. While music is playing, it can return above a windowed game with or without borders.
- You can't reply to a message from the bar.
- An app's very first notification also shows in Windows: IslandBar Lite only turns its banner off from then on.
- If IslandBar Lite crashes or is force-stopped, Windows banners stay off until the next launch followed by a "Quit".
- Outside Discord, clicking a notification opens the app, not the exact message.
- Replaying the click relies on an internal Discord mechanism that a Discord update could change. The click would then simply open Discord.
- Opening a Microsoft Store app yourself doesn't always clear its notifications from the bar: `Delete` removes them.
- Changing the audio output relies on an undocumented Windows interface that a Windows update could break.
- Windows doesn't give the track's address: in an app such as Spotify, clicking the cover art brings it to the front without opening the track's page. If the tab title doesn't contain the track title, only the browser comes to the front.
- Software that listens to the microphone in the background, such as a clip recorder, keeps the dot on and therefore the bar visible.
- A microphone plugged in while the bar is running can take up to a minute to be followed.
- On keyboards where `AltGr` + the key to the left of `1` types a character, such as `\` on a Spanish keyboard, the island's shortcut catches that combination.
- The camera dot hasn't been tried with a real webcam yet.
- Tested on a single PC, running Windows 11 (build 26200).

## Credits and archive

> Designed and coded with Anthropic's **Claude Opus 5.5**, in Claude Code. Logo drawn with Codex.

[Version 1.7.0 home screen](https://github.com/LKDM7/IslandBar-Lite/blob/v1.10.0/assets/demo/home-170.png) · [Earlier interface in a GIF](https://github.com/LKDM7/IslandBar-Lite/blob/v1.10.0/assets/demo/demo-en.gif)

## License

[MIT](LICENSE).
