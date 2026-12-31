# iPega router architecture and desktop handoff

The working setup is a single Windows application, `iPega/PadReader.exe`. Start with [Setup and dependencies](SETUP.md). Pairing, driver installation, and HidHide configuration are local to each PC. A Git checkout carries the code and build instructions.

For desktop setup, follow the [Desktop Maintainer handoff](DESKTOP-MAINTAINER.md) and complete its sign-off record.

## Data flow

```text
iPega PG-SW023 in Android Bluetooth mode
  → Windows Bluetooth gamepad HID
  → WinMM Device.Find / Device.Read
  → Routing.cs worker
      ├─ latest input snapshot → WinForms viewer
      ├─ Xbox passthrough → ViGEmClient → ViGEmBus → virtual Xbox 360 pad → XInput
      └─ WASD + mouse → Win32 SendInput → Windows keyboard and pointer input
```

| Component | Responsibility |
| --- | --- |
| [Reader.cs](iPega/Reader.cs) | Finds the physical controller and defines the input report. The viewer displays the worker's latest snapshot and selects the output mode. The WinMM selector requires vendor/product `1949/0402`, 15 buttons, four axes, and the expected capabilities. |
| [Routing.cs](iPega/Routing.cs) | Owns the input worker and both output modes. Xbox routing converts axes, D-pad and buttons to an Xbox 360 report. The iPega's B09/B10 trigger inputs are binary. Keyboard/mouse routing maps the left stick to held W/A/S/D keys and the right stick to relative pointer motion. |
| [Extras.cs](iPega/Extras.cs) | Reads the controller's Raw Input collection for the viewer's extra diagnostics. Output routing uses the WinMM report. |
| HidHide | Optionally restricts access to the physical gamepad collection. The reader is allowlisted by its full executable path. Games can still use the virtual Xbox pad. |

Monitor mode is the default. Xbox passthrough owns a single virtual target and submits reports when the input changes. Leaving Xbox mode or losing the controller removes that target. Keyboard/mouse mode presses a key when its direction reaches 50% deflection and releases it below 35%. The right stick uses a radial dead zone and a speed curve. The worker releases its held keys on disconnect, mode change, and normal exit.

The worker waits 4 ms between connected reads and 200 ms between discovery attempts while disconnected. The viewer reads snapshots on its own timer and can be minimized while routing continues. The measured interval in the footer includes polling and scheduling overhead. Bluetooth transmission and game processing are outside that measurement.

## Recreate and verify on the desktop

1. Pair the iPega in Android Bluetooth mode and build using `Run Android.cmd`. In **Monitor only**, confirm that both sticks, the D-pad, and face buttons show activity. Run `"Run Android.cmd" --test` from Command Prompt for offline checks. After building, `start /wait "" "iPega\PadReader.exe" --check` returns **0** when a matching device is readable or **2** when it is unavailable.
2. For Xbox mode, install the driver and copy the x64 client DLL as described in [Setup](SETUP.md). Keep x360ce closed during operation. Select **Xbox passthrough** and verify that one Xbox 360 pad appears in Steam or an XInput tester. Move both sticks and press buttons to confirm live reports before changing HID visibility.
3. If using HidHide, allowlist the desktop's full path to `PadReader.exe`. Hide only the PG-SW023 gamepad collection matching `VID&00021949_PID&0402&COL04`. Use the desktop's own device instance. Reconnect the iPega if the filter has yet to attach. Confirm that the reader still sees physical input, a non-allowlisted controller viewer cannot open the physical gamepad, and the virtual pad remains visible and responsive. Update the allowlist if the executable moves.
4. In PoE2, test **Xbox passthrough** by checking that the game switches to controller mode. Then select **Left stick WASD + right stick mouse**, use the game's keyboard-and-mouse input mode, and check movement, pointer aim, and immediate release at centre. Switch to **Monitor only** to pause output.

The laptop passed the XInput, HidHide, and live PoE2 checks above. Run them again on the desktop to account for its own Bluetooth pairing and driver setup.
