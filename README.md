# Critter Button

Turn a noisy one-key fidget toy into a real button for your Windows PC. Press the frog, open a website. Press the seagull, mute your music.

These toys are a single keyboard switch with an animal on top that croaks, quacks or yells "mine!" when you press it. The USB-C port on most of them seems to be for charging only, so the computer never sees the press. Critter Button **listens for the toy's sound through your microphone** instead. No soldering, no opening the toy.

![The Critter Button window](docs/screenshot.png)

## Set it up

You need Windows 10 or 11 and a microphone (a webcam or headset is fine).

1. Download [**CritterButton.bat**](https://github.com/sambellettiere-ship-it/critter-button/releases/latest/download/CritterButton.bat) and double-click it. Windows may warn you because it is a script from the internet. You can read it in Notepad first; choose **More info > Run anyway** to continue.
2. Click **Teach its sound** and press your toy 5 times, letting each sound finish.
3. Choose what it does: open a website, open an app or file, or press a keyboard shortcut or media key.

Close or minimize the window and it keeps listening from the icon by the clock. Right-click that icon to pause or exit.

## Which toys work?

Any toy that plays the same sound each time should: frogs, seagulls, ducks, cats, pigs, lizards and so on. Nothing about a particular animal is built in, because the app learns whatever you play it.

- **Several toys:** click **Add toy** and give each one its own action.
- **Two identical toys** can't be told apart. The app tells you if a new toy sounds just like one you already taught it.
- **A toy that rotates through different sounds:** add it once per sound and give each entry the same action.
- **Very short sounds** (under about a tenth of a second) are ignored so that typing doesn't set it off.

It was built for a coquí frog. If you try another critter, please [open an issue](https://github.com/sambellettiere-ship-it/critter-button/issues) and say how it went.

## If it misbehaves

| Problem | Try |
| --- | --- |
| It misses presses | Move **Sensitivity** toward Eager, or teach it again with the toy where it normally sits |
| It goes off by itself | Move **Sensitivity** toward Strict |
| "Can't hear a microphone" | Pick another microphone, and allow desktop apps in Windows Settings > Privacy > Microphone |
| It hears you but never the toy | Turn off noise suppression for your microphone; it can erase sounds that aren't speech |

Expect a delay of a bit under half a second, because the app has to hear the start of the sound first.

## Privacy

Sound is checked in memory on your PC. It is never recorded, saved or sent, and the app makes no network connections of its own. What it saves is a small numeric fingerprint of each toy, along with your settings.

## How it works

`CritterButton.bat` is the installer and the full source code in one file. It uses the C# compiler that ships with Windows to build `CritterButton.exe` in `%LOCALAPPDATA%\CritterButton`, then starts it.

The app splits sound into 24 pitch bands about 60 times a second. When something louder than the background happens, it compares the last third of a second with the fingerprints it learned.

## Uninstall

Untick **Start with Windows**, right-click the icon and choose **Exit**, then delete the folder `%LOCALAPPDATA%\CritterButton`.

## Changing the code

Edit `CritterButton.bat` below the `*/` line and double-click it to rebuild. Stick to C# 5, which is what the built-in compiler understands, and keep Windows (CRLF) line endings. The tests in `tests/` play made-up toy sounds through the real detection code, and run on Windows for every push.

## License

[MIT](LICENSE)
