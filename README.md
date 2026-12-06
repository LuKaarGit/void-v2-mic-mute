# VOID v2 Mic Mute

Turn the **multifunction button** on the Corsair VOID WIRELESS v2 headset (the one on the left earcup that does play/pause and answers calls) into a **microphone mute toggle**.

iCUE only lets you remap the scroll-wheel press on this headset, not the multifunction button. This tiny Windows background app fills that gap.

## What it does

- Press the headset button → your headset mic is muted or unmuted.
- Low beep = **muted**. Double high beep = **unmuted**.
- The headset's Play/Pause signal is blocked, so your music doesn't pause.
- Play/Pause keys on your **keyboard or other devices still work normally**. Only presses that come from the headset are captured.
- No window, no tray icon, almost no CPU/RAM use. It starts with Windows.

## Install

1. Download this repo: **Code → Download ZIP**, then extract it.
2. Double-click **`install.bat`**.

That's it. The app is compiled on your PC with the C# compiler that ships with Windows, so there's no prebuilt `.exe` to trust. You can read all the code in [`src/VoidMicMute.cs`](src/VoidMicMute.cs).

It installs to `%LOCALAPPDATA%\VoidMicMute` and adds a shortcut to your Startup folder.

## Uninstall

Double-click **`uninstall.bat`**. The button goes back to Play/Pause.

## Good to know

- **Software mute, not headset mute.** This mutes the mic in Windows (the same as the mute toggle in Sound settings). Nothing gets through, but you won't hear the headset's own "mic off" voice prompt and its mic LED won't change. The scroll-wheel press still does the headset's hardware mute if you want that.
- **Answering calls:** the button no longer sends Play/Pause, so it can't answer calls in apps that use it.
- Requires Windows 10/11 (needs .NET Framework 4.x, which is built in). iCUE can stay installed.

## Troubleshooting

**Nothing happens when I press the button**

Run it in debug mode and check the log:

```
taskkill /im VoidMicMute.exe /f
"%LOCALAPPDATA%\VoidMicMute\VoidMicMute.exe" --debug
```

Press the button a few times, then open `%LOCALAPPDATA%\VoidMicMute\VoidMicMute.log`.

- **No `rawinput` lines with `headset=True`:** your headset may report a different USB ID. Look up yours in Device Manager (headset → Properties → Details → Hardware Ids), change `HEADSET_HW` at the top of `src/VoidMicMute.cs` to match, and run `install.bat` again.
- **`mic muted=` shows nothing:** your mic's name in Windows doesn't contain "VOID". Change `MIC_NAME_MATCH` to part of the name shown under Sound settings → Input.

Tested with the **VOID WIRELESS v2** (USB ID `VID_1B1C&PID_2A08`). Other VOID models may work with the tweaks above. Pull requests welcome!

## How it works

The headset sends its button press through its own HID "consumer control" interface. The app:

1. Listens for raw input from that interface, so it knows which device sent the key.
2. Uses a low-level keyboard hook to block the `Play/Pause` key **only** when it came from the headset.
3. Toggles mute on the headset's microphone through the Windows Core Audio API.

## License

MIT. Not affiliated with Corsair.
