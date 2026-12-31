# iPega controller routing on Windows

[Architecture and desktop handoff](ARCHITECTURE.md) explains how the components fit together and how to verify a second PC.

## Requirements

- A 64-bit Windows 10 or 11 PC with Bluetooth and the .NET Framework 4.x compiler supplied with Windows.
- An iPega PG-SW023 paired in Android Bluetooth mode. With the cable unplugged and the pad off, hold **Y + Home** until LED 1 flashes, then pair **PG-SW023** in Windows.

Run `Run Android.cmd` to build the reader, run the self-tests, and open it in **Monitor only**. Close the reader before rebuilding. **Left stick WASD + right stick mouse** works with the Windows input APIs and requires no controller driver.

## Xbox passthrough dependencies

1. Install the signed [ViGEmBus 1.22.0 release](https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0). The upstream project is retired. [End-of-life notice](https://docs.nefarius.at/projects/ViGEm/End-of-Life/)
2. Place the compatible **x64 native `ViGEmClient.dll`** alongside `iPega/PadReader.exe`. The build tested on this laptop used the DLL extracted by [x360ce v4.34.0.0](https://github.com/x360ce/x360ce/releases/tag/4.34.0.0). After launching that release, look in its data directory under `Temp\ViGEmClient.dll.*\ViGEmClient.dll`. Copy the DLL into `iPega` and exit x360ce. The reader can then create and feed the virtual controller itself. [Upstream ViGEm client](https://github.com/nefarius/ViGEmClient)
3. Select **Xbox passthrough** in the reader. Steam or another XInput application should see an Xbox 360 controller.

## Optional device filtering

Use [HidHide](https://github.com/nefarius/HidHide/releases) if applications detect both the physical iPega and the virtual controller. In HidHide, add the full path to `PadReader.exe` to the application allowlist first. Hide only the iPega's **HID-compliant game controller** collection (`VID&00021949_PID&0402&COL04`). Keep the virtual Xbox device and the iPega's other HID collections visible. If the filter does not take effect immediately, reconnect the iPega. [HidHide setup guide](https://docs.nefarius.at/projects/HidHide/Simple-Setup-Guide/) · [Troubleshooting](https://docs.nefarius.at/projects/HidHide/FAQ/)

## Verification

- Run `"Run Android.cmd" --test` from Command Prompt for offline mapping checks.
- On the development laptop, the reader could still read the physical pad with HidHide enabled. An unlisted copy of the reader could not. The virtual Xbox pad remained visible through XInput.
- Live PoE2 testing confirmed left-stick WASD and right-stick mouse operation. Steam detected the virtual pad, and PoE2 switched to its native controller mode.
- The footer reports the observed worker polling interval. That figure does not include Bluetooth or game latency.
