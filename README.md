# Critter Button

Turn a noisy one-key fidget toy into a real button for your Windows PC. Press the frog, open a website. Press the seagull, mute your music.

These toys are a single keyboard switch with an animal on top that croaks, quacks or yells "mine!" when you press it. The USB-C port on most of them seems to be for charging only, so the computer never sees the press. Critter Button **listens for the toy's sound through your microphone** instead. No soldering, no opening the toy.

<img src="docs/screenshot.png" width="450" alt="The Critter Button window, listening for a toy named Frog">

## Set it up

You need Windows 10 or 11 and a microphone (a webcam or headset is fine).

1. [**Download the ZIP**](https://github.com/sambellettiere-ship-it/critter-button/archive/refs/heads/main.zip), right-click it and choose **Extract All**.
2. Open the extracted folder and double-click **Install.bat**. See [the note on warnings](#windows-or-antivirus-warnings) if something objects.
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
| It goes off by itself | Move **Sensitivity** toward Strict |
| "Can't hear a microphone" | Pick another microphone, and allow desktop apps in Windows Settings > Privacy > Microphone |
| It hears you but never the toy | Turn off noise suppression for your microphone; it can erase sounds that aren't speech |

Expect a delay of a bit under half a second, because the app has to hear the start of the sound first.

## Windows or antivirus warnings

Critter Button is a hobby project, so it isn't signed by a known publisher, and it builds a brand-new program on your PC that listens to the microphone. Security software is right to be curious about that. Bitdefender blocked an earlier version.

Please don't turn your antivirus off for it. Read `Install.bat` and `CritterButton.cs` first; both are plain text. If you're satisfied and it is still blocked, you can report a false positive to your antivirus maker or allow just this program. If you're not sure, don't run it.

## Privacy

Sound is checked in memory on your PC. It is never recorded, saved or sent, and the app makes no network connections of its own. What it saves is a small numeric fingerprint of each toy, along with your settings.

## How it works

`CritterButton.cs` is the whole app. `Install.bat` builds it with the C# compiler that ships with Windows, puts `CritterButton.exe` in `%LOCALAPPDATA%\CritterButton` and starts it.

The app splits sound into 24 pitch bands about 60 times a second. When something louder than the background happens, it compares the last third of a second with the fingerprints it learned.

## Uninstall

Untick **Start with Windows**, right-click the icon and choose **Exit**, then delete the folder `%LOCALAPPDATA%\CritterButton`.

## Changing the code

Edit `CritterButton.cs` and run `Install.bat` to rebuild. Stick to C# 5, which is what the built-in compiler understands. The tests in `tests/` play made-up toy sounds through the real detection code, and run on Windows for every push.

## License

[MIT](LICENSE)
