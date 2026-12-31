# iPega PG-SW023 · Android Bluetooth reader for Windows

This portable viewer checks controller input before assigning controls in games. Use a 64-bit Windows 10 or 11 PC with Bluetooth and the Windows .NET Framework 4.x compiler. Tested on Windows 10. No separate SDK or administrator access is required for the local build.

## Android Bluetooth · tested

1. Start with the cable unplugged and the pad off. Hold **Y + Home** until LED 1 flashes, then pair **PG-SW023** in Bluetooth settings.
2. Double-click **Run Android.cmd**. This builds the reader locally, runs its self-tests and opens it. Close the previous reader before rebuilding. After the first build, you can open `iPega/PadReader.exe` directly.
3. Move the sticks and D-pad, press the buttons, then release both triggers. Use **Reset view** to clear the in-memory history. The reader is read-only.

The tested Android profile uses 1949 / 0402. ZL is B09 / C5 (brake), ZR is B10 / C4 (accelerator). Each trigger reported 0 or 255. No intermediate value was observed. The two rear controls showed no independent gamepad or consumer-control events during isolated taps and holds with the existing settings. The Android profile does not provide motion or rumble.

![Android reader with simulated inputs](iPega/Preview.png)

## When changing from Switch mode

Charge the controller, unplug USB, and start with the pad off. If Windows still lists **Pro Controller** for this pad and cannot find the Android pairing, remove that pairing first. Open Bluetooth discovery and use **Y + Home** until LED 1 flashes rapidly. The Android reader waits for the matching profile and resumes after reconnecting. The app does not start with Windows.

## Rear buttons

The live test used A taps between isolated rear presses and holds. All A taps arrived. Neither rear control produced a separate gamepad button or consumer-control event in that configuration. No stored assignments were changed. An onboard combination may look identical to pressing the original buttons. Avoid holding + together with a rear button during testing because that can enter programming.

## Updating

Pull updates with the reader closed, then run the launcher again. Compiled binaries are excluded from Git. Use `"Run Android.cmd" --test` from Command Prompt to compile and run the offline tests without opening a window. The optional [Build.ps1](iPega/Build.ps1) also regenerates the simulated preview.

The [manufacturer manual](https://ipega.hk/uploads/202008/5f44c4c46fa38.pdf#page=1) covers pairing modes and onboard programming. The reader does not send device commands, listen to the keyboard or mouse, or change controller settings.
