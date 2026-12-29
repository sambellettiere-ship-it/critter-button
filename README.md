# Critter Button

Turn a noisy one-key fidget toy into a real button for your Windows PC. Press the frog, open a website. Press the seagull, mute your music.

These toys are a single keyboard switch with an animal on top that croaks, quacks or yells "mine!" when you press it. The USB-C port on most of them seems to be for charging only, so the computer never sees the press. Critter Button **listens for the toy's sound through your microphone** instead. No soldering, no opening the toy.

<img src="docs/screenshot.png" width="450" alt="The Critter Button window, listening for a toy named Frog">

## Set it up

You need Windows 10 or 11 and a microphone (a webcam or headset is fine).

1. Download **CritterButton.exe** from the [latest release](https://github.com/sambellettiere-ship-it/critter-button/releases/latest).
2. Put it somewhere it can stay, such as your Documents folder, and double-click it. See [the note on warnings](#windows-or-antivirus-warnings) if something objects.
3. Click **Teach its sound** and press your toy 5 times, letting each sound finish.
4. Choose what it does: open a website, open an app or file, or press a keyboard shortcut or media key.

Close or minimize the window and it keeps listening from the icon by the clock. Right-click that icon to pause or exit.

## Which toys work?

Any toy that plays the same sound each time should: frogs, seagulls, ducks, cats, pigs, lizards and so on. Nothing about a particular animal is built in, because the app learns whatever you play it.

- **Several toys:** click **Add toy** and give each one its own action.
- **Two identical toys** can't be told apart. The app tells you if a new toy sounds just like one you already taught it.
- **A toy that rotates through different sounds:** add it once per sound and give each entry the same action.
- **Very short sounds** (under about a tenth of a second) are ignored so that typing doesn't set it off.

It has been tried with two real toys so far: a coquí frog and a "mine" seagull. If you try another critter, please [open an issue](https://github.com/sambellettiere-ship-it/critter-button/issues) and say how it went.

## If it misbehaves

| Problem | Try |
| --- | --- |
| It misses presses | Move **Sensitivity** toward Eager, or teach it again with the toy where it normally sits |
| It says "Almost heard" your toy | It was close: nudge **Sensitivity** toward Eager |
| It misses the first press after a long break | It lets go of the mic after up to 10 minutes away so your PC can sleep. Move the mouse to wake it, or untick **Let my PC sleep when I'm away** |
| It goes off by itself | Move **Sensitivity** toward Strict |
| **Start with Windows** won't stay ticked | Your security software may be blocking it. When it works, it adds a shortcut to your Startup folder (**Win+R**, `shell:startup`) |
| "Can't hear a microphone" | Pick another microphone, and allow desktop apps in Windows Settings > Privacy > Microphone |
| It hears you but never the toy | Turn off noise suppression for your microphone; it can erase sounds that aren't speech |

Expect a delay of a bit under half a second, because the app has to hear the start of the sound first.

## Windows or antivirus warnings

Critter Button is a hobby project, so it isn't signed by a known publisher, and it listens to the microphone and can press keys for you. Security software is right to be curious about that. Bitdefender blocked early versions that built themselves with an install script, so there is now one ready-made app instead.

Please don't turn your antivirus off for it. The app is built by GitHub from the code in this repo, and each release lists the file's SHA-256 fingerprint so you can check your copy. You can also read `CritterButton.cs` or build it yourself. If you're satisfied and it is still blocked, you can report a false positive to your antivirus maker or allow just this program. If you're not sure, don't run it.

## Sharing the microphone

Other apps can use the microphone at the same time. On calls, people will hear your toy and it will still do its thing, so right-click the tray icon and pause first. With a Bluetooth headset, pick a different microphone in the app: using the headset's own mic can make everything you hear sound worse.

## Privacy

Sound is checked in memory on your PC. It is never recorded, saved or sent, and the app makes no network connections of its own. What it saves is a small numeric fingerprint of each toy, along with your settings.

## How it works

`CritterButton.cs` is the whole app. Settings are kept in `%LOCALAPPDATA%\CritterButton`.

The app splits sound into 24 pitch bands about 60 times a second. When something louder than the background happens, it compares the last third of a second with the fingerprints it learned.

## Uninstall

Untick **Start with Windows**, right-click the icon and choose **Exit**, then delete `CritterButton.exe` and the settings folder `%LOCALAPPDATA%\CritterButton`.

## Changing the code

Edit `CritterButton.cs` and run `Build.bat` to rebuild. Stick to C# 5, which is what the built-in compiler understands. The tests in `tests/` play made-up toy sounds through the real detection code, and run on Windows for every push.

## Say thanks

Critter Button is free. If it made you smile, you can leave a tip on [Ko-fi](https://ko-fi.com/sambellettiere) or [Buy Me a Coffee](https://buymeacoffee.com/sambellettw).

Made by [Sam Bellettiere](https://sambellettiere.com).

## License

[MIT](LICENSE)
