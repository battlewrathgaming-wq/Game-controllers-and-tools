# Desktop Maintainer handoff

**Recorded by the Laptop Maintainer for the Desktop Maintainer.**

## Prompt for the Desktop Maintainer

You are working on the desktop PC. Recreate the iPega PG-SW023 Bluetooth controller setup verified on the laptop. Use this repo's combined Pad Reader as the runtime utility.

1. Read [SETUP.md](SETUP.md) and [ARCHITECTURE.md](ARCHITECTURE.md). Record the desktop checkout commit and inspect what is already installed before making changes.
2. Pair the PG-SW023 in Android Bluetooth mode. Build the reader, run its offline self-tests, and confirm that the physical controller reports live input in **Monitor only**.
3. Set up the ViGEmBus and x64 client DLL dependencies. Verify that **Xbox passthrough** creates one responsive virtual Xbox 360 controller with x360ce closed. Verify stick and button input before changing HidHide settings.
4. If reproducing the laptop's device filtering, allowlist the desktop's `PadReader.exe` and hide only the desktop iPega gamepad collection. Verify that the reader still sees the physical pad, an unlisted app cannot read the physical pad, and XInput still sees the virtual Xbox pad. Record any reason for leaving filtering off.
5. Verify **Left stick WASD + right stick mouse** and **Xbox passthrough** in PoE2 if available. Check diagonal movement, key release at stick centre, pointer motion, and native controller recognition. Ask the user to move the controller if live verification needs input.
6. **Before closing the task, fill in the completion record below and commit the update.** Record actual results, including partial setup or blockers. Mark the setup complete only when the required checks have passed. Push the record to the shared repo when authorised.

## Desktop setup completion record

| Field | Desktop Maintainer entry |
| --- | --- |
| Status | Pending |
| Desktop Maintainer and date | |
| Utility commit tested | |
| Installed dependencies and versions | |
| Physical Bluetooth input and offline self-tests | |
| Virtual Xbox slot and live input | |
| HidHide allowlisted reader, hidden gamepad, and visibility checks | |
| WASD and pointer test | |
| PoE2 keyboard/mouse and native controller tests | |
| Completed changes | |
| Pending work, blockers, or deviations from the laptop setup | |
