# Product design

## Scope and display policy

Emerald Veil preserves the selected 4K green rainforest-and-cat asset, the one-shot Windows wallpaper/lock-screen recovery entry, and the original Windows-native Bubbles visual effect. The static image contract is [Windows background recovery](windows-background.md). Static wallpaper still covers all Windows monitors, including VDD and remembered detached screens. Changing that image does not start, stop or reconfigure Wallpaper Engine or Bubbles and does not require rebuilding the app; Bubbles has its own pinned scene independent of desktop wallpaper changes. The rejected cat-layer experiment is not part of the product.

Automatic and explicit Bubbles display use one **physical-desktop-only** target policy. The resolver uses the current Windows device identity, prefers the primary eligible physical desktop screen, and excludes VDD, instrument displays, unknown identities and active blackout targets. It never substitutes an instrument panel or VDD for a powered-off physical screen. With no eligible screen, the installed app remains enabled and keeps measuring idle time, but launches no renderer and shows no background. It keeps sampling and uses the normal idle policy when an eligible screen returns.

VDD is intentionally excluded because this machine's native Bubbles build did not render reliably with its display-device enumeration. The accepted fallback is no automatic Bubbles on VDD, not custom-drawn bubbles, `/t`, a compatibility DLL, a Windows binary patch or a display-driver reset. Ordinary Windows wallpaper on VDD remains enabled.

## Rendering and lifetime

After 360 seconds of reliable inactivity, the user-session watchdog manually starts the installed `%WINDIR%\System32\Bubbles.scr /s`. Before launch, the eligible physical target shows The Green River (Steam Workshop 2408302288). With a VDD, prefer the already running user-session Wallpaper Engine and only the properties for this scene on the VDD, with audio muted. Changing the desktop selection never substitutes another scene. If the renderer or scene is unavailable, use the display-specific scene render saved at `%LOCALAPPDATA%\EmeraldVeil\TheGreenRiver.png`, then the Windows wallpaper/color/fit for the VDD or single desktop. A single physical display without a VDD always prefers that saved frame when present, even if Wallpaper Engine starts, preserving the original color grading. Render each saved frame in Wallpaper Engine with the same vivid color settings at the target screen size (3840 × 2160 desktop, 2880 × 1800 laptop). The presenter fits it proportionally. Matching the panel aspect ratio avoids letterboxing and preserves the bridge and boats. The app does not redistribute Workshop files. The native renderer then takes its normal entry snapshot. **Wallpaper Engine is never globally stopped, paused, replayed or reconfigured by this app**, including on initialization failure.

The selected material is prepared by a full-size, click-through, non-activating WPF background. For Wallpaper Engine material, one exact offscreen pop-out and DWM thumbnail may be used as the material source; this is not continuous VDD screen capture. The native Bubbles window is selected only from the exact owned child process; other visible windows from that child are hidden. The HWND keeps the complete Windows-native glass/background composite with full-opacity layering, no-activate, tool-window and topmost styles at the target's physical rectangle. It is never black-color-keyed because that corrupts partially transparent glass into opaque dark rings. Microsoft continues to own the bubble colors, glass, motion, collisions, density and boundary behavior. The project does not draw replacement bubbles.

At entry, a DWM flush alone cannot establish that the scene has drawn its first frame. The app samples a 24 × 14 grid on the physical target before and just after native startup, in memory only. Two consecutive samples must be clear of a nearly uniform gray covering at least three quarters of the grid. This allows a few colored bubbles over a blank frame and preserves varied grayscale images. An intentional Windows solid background needs no image check. If the scene stays blank for 1.2 seconds, the app removes its thumbnail and checks the saved frame underneath. A missing or blank saved frame falls back to Windows wallpaper. A blank Windows wallpaper or native composite triggers the existing bounded recovery. After a blank native snapshot, retries move to the next available static fallback until recovery resets. The status command reports the actual background file and fallback reason.

Per-Monitor V2 awareness is established before the first HWND. Window placement uses physical pixels, not guessed monitor indices or WPF DIPs. Display/DPI messages invalidate a target check rather than unconditionally restarting a launch. Actual target changes remove the old presentation before re-selection. A 100 ms background maintenance tick keeps the image immediately below the native HWND; the native layer checks its bounds/styles at 250 ms. Both verify exact process ownership, and native placement is serialized with cancellation so an old maintenance tick cannot re-show a cancelled window.

A current-session cross-process file lease and process check refuse duplicate native instances without killing an unknown owner. Every owned child is placed in a kill-on-close Job Object. Normal dismissal removes the background before native teardown and hides only a HWND still belonging to the owned process. Exit, crash and replacement cannot leave a second renderer behind. Session 0 is rejected before startup-registration or desktop commands.

Initialization is bounded: the native window deadline is five seconds and the presenter has a six-second cancellation-aware limit. Hidden, initializing and usable-window states are distinct. Failures receive a five-second cooldown, then a thirty-second cooldown; the third failure suspends automatic attempts for the current idle episode. New meaningful input, an explicit permitted retry or a target change resets recovery. Thirty seconds of stable presentation clears old failures. A one-second reconciliation check does not authorize endless relaunches.

## Input, preview and controls

The watchdog samples `GetLastInputInfo` every 50 ms. The narrow low-level in-memory classifier ignores an exact zero-displacement `WM_MOUSEMOVE`. For idle accounting it also defers a lone injected nonzero reposition; a second injected move within 250 ms confirms remote movement. The event itself is still delivered. A changed raw tick can remain pending for one sample while its hook classification arrives. Valid or still-unclassified activity is accepted by the next sample. Physical motion, a confirmed injected movement stream, buttons, wheel and keyboard dismiss the presentation. Hook installation failure does not make changed input indefinitely invisible.

The classifier retains only the previous point and minimal sequence/tick state. It records no key contents, program identities, activity logs or persistent coordinates. There is no remote-product allowlist. Remote tools share the normal interactive desktop; the app never locks the session or enters secure desktop.

The same watchdog counts XInput controller buttons, held controls, and stick or trigger movement beyond the standard dead zones as activity. Controller activity dismisses Bubbles and restarts the existing idle timer. Connected neutral controllers do not keep the session active, and no controller input is stored.

Sustained non-system audio playback on the default multimedia output (peak × session volume > 0.0001 with both the endpoint and session unmuted and nonzero volume, spanning at least 2.5 seconds with gaps up to 1.5 seconds) also resets the automatic idle timer, so watching video or listening to audio without moving the mouse does not trigger automatic Bubbles and resumed playback dismisses an automatic screen saver. The Windows System Sounds session (`IsSystemSoundsSession`), brief notification chimes under 2.5 seconds, and muted, zero-volume or quiet endpoints count as idle. Explicit display requests (`Ctrl+Win+E`, tray double-click/menu and preview) are not blocked or dismissed by audio playback.

Disable, unreliable input, target exclusion and meaningful activity outrank every explicit display request. The product has no user/session pause mode. `--preview` is input-dismissible and lasts at most 15 seconds. `--show-now` remains input-dismissible and cannot bypass Disable or target exclusion. Preview expiry without user input cannot immediately become another idle launch. Reopening an already running executable with no arguments queries status rather than forcing a preview.

The existing tray offers a native status dialog with the display target, idle time and expandable failure details, true “start screen saver now”, bounded preview and per-user startup. There is deliberately no pause or resident-exit item: the sole resident owns `Ctrl+Win+E`, so casually terminating it would silently disable the shortcut. The resident registers the same executable with Windows application restart for unexpected crash/hang or Restart Manager recovery; this adds no second process, service or task. Double-clicking the tray icon starts the true screen saver. `Ctrl+Win+E` does the same through the already-required `WH_KEYBOARD_LL` observer; no second hotkey service/task is installed. The exact chord is consumed, then the controller waits for every chord key to be released and for a 250 ms stable-input interval before baselining, so its own key-up cannot dismiss the new presentation. A new unrelated key press, meaningful mouse activity, locking or suspending cancels a pending shortcut, and unlocking or waking clears any missed key-up and retries a failed input observer installation. `--status` uses a bounded current-user/current-session named pipe and does not create a missing controller. No service, new task, network listener, persistent telemetry or extra watchdog is introduced.

## Source install and removal

The current lifecycle receipt is `%LOCALAPPDATA%\EmeraldVeil\last-result.json` (`emerald-veil.result.v1`): `reason_zh` explains startup, exit, or unhandled exceptions. The read-only `--status` command reports a missing resident without replacing this receipt. A successful startup is not visual acceptance; forced termination or power loss can only be recognized by a subsequent live status check. Existing caught presentation errors remain available through `--status`.

Windows 11 with PowerShell 7 is the tested target; building the app also needs the .NET 10 SDK. Run these from the repository root without administrator rights:

```powershell
pwsh -NoProfile -File .\scripts\Install-EmeraldVeil.ps1 -Action Install
pwsh -NoProfile -File .\scripts\Set-NativeBubbles.ps1 -Action Enable
pwsh -NoProfile -File .\scripts\Set-NativeBubbles.ps1 -Action Verify
```

The default Install publishes the current source as a self-contained single-file win-x64 executable before installation. An explicit `-SourcePath` uses that executable without rebuilding; Verify and Remove do not build. `Disable` stops the overlay while keeping Windows' automatic screen-saver trigger off. `Install-EmeraldVeil.ps1 -Action Remove` uninstalls the owned resident; `Set-NativeBubbles.ps1 -Action Restore` restores the exact first-enable machine preimage. The static wallpaper is independently applied and verified with `Set-WindowsBackground.ps1` as described in [Windows background recovery](windows-background.md).

## Windows configuration and restoration

`Set-NativeBubbles.ps1 -Action Enable` maintains the following per-user values and reads back their types and runtime state:

| Location | Value | Required setting |
| --- | --- | --- |
| `HKCU\Control Panel\Desktop` | `SCRNSAVE.EXE` | absolute system `Bubbles.scr` path, REG_SZ |
| same | `ScreenSaveTimeOut` | `360`, REG_SZ |
| same | `ScreenSaveActive` | `0`, REG_SZ |
| same | `ScreenSaverIsSecure` | `0`, REG_SZ |
| `HKCU\Software\Microsoft\Windows\CurrentVersion\Screensavers\Bubbles` | `Radius` | `1130000000`, REG_DWORD |
| same Bubbles key | `ShowBubbles` | `1`, REG_DWORD |
| same Bubbles key | `MaterialGlass` | `1`, REG_DWORD |
| `HKCU\Software\EmeraldVeil` | `NativeBubblesEnabled` | `1` enabled, `0` explicitly disabled, REG_DWORD |

Windows' own automatic trigger stays off to prevent a competing screen saver. **This is not the same as disabling Emerald Veil.** The app's enabled flag and direct `HKCU\...\Run` value `Emerald Veil Native Bubbles` remain active. A normal login starts the app enabled; there is no separate session-pause state. The resident checks runtime active/timeout/secure settings on its first monitor tick and every 30 seconds, repairing only observed drift to false/360/false. If Windows temporarily rejects the check or repair at logon, the resident keeps sampling and the next scheduled check tries again. The native radius is an undocumented Windows implementation detail; the app does not derive size or density from DPI, monitor inches or a replacement renderer, and updates require real visual verification.

The first Enable flushes exact registry presence/kind/value and runtime state to the durable local `native-bubbles-preimage.json`; repeated enables validate but never overwrite it. Enable and Restore accept only v4 preimages, including all 11 registry values and their original startup metadata. Disable first prevents relaunch by clearing the enabled flag and Windows automatic trigger, then stops matching system-path renderers only in the current user session. Cleanup failure must not roll the flags back to enabled. Remove deletes only the owned startup registration and installation. Installation stages and hashes the single executable, and rollback can restore `.previous` only if the current attempt actually replaced the target; an unrelated older backup is never used after a pre-replacement failure.

## Blackout coordination

A blackout owner holds the lifetime marker `Local\EmeraldVeil.ExternalProtectionPause` with `initiallyOwned:false`; no wait or ReleaseMutex is required. A legacy unscoped marker excludes all targets. A scoped per-monitor marker excludes that monitor. The shared idle clock continues; removing the last marker returns to the normal target/idle policy. No blackout marker changes the enabled flag, startup registration, screen-saver timeout or topology. The physical-only policy means an excluded physical screen does not redirect Bubbles to VDD.

## Deferred visual refinements

A left-edge background wrap or offset can still occur with Wallpaper Engine on a multi-display desktop. Exact source-client geometry and DWM sampling have a tested candidate, but it has not completed publish-build, deployment and physical-screen acceptance; it is not part of the installed runtime. Do not describe the defect as fixed, conceal it with a mask, or apply a universal 200-pixel offset without checking the actual material.

A modest native Bubbles speed increase is also deferred. The shipped profile does not manage `TurbulenceSpeed` or `TurbulenceForce`; no custom renderer, binary patch or unverified motion preset is shipped. Resume these refinements only for an explicit follow-up, not through a new automatic task. Deferral closes the bounded maintenance scope, not the missing visual acceptance.

## Acceptance and limits

Release tests cover input classification, preview cancellation/deadlines, `Ctrl+Win+E` source contract and release-safe baseline, positive physical identity, VDD/instrument/unknown exclusions, recovery delays/suspension, source teardown order, exact ownership, durable v4 native visual-profile preservation, bounded control and emergency disable. Build, policy tests, script parsing, installed/source SHA-256 parity and resident/hotkey acceptance are separate checks. Installer `Verify` must see exactly one healthy interactive resident with `hotKeyAvailable=true`. Final delivery then performs a real host-injected `Ctrl+Win+E` after every install/cleanup action and observes native Bubbles appear and dismiss on input; a prior synthetic E2E cannot stand in for this final steady-state check. The installer refuses before replacement when its host job has JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE because a child resident would otherwise appear healthy briefly and die when the deployment command returns. Normal user PowerShell and logon are unaffected; automated deployment must use an out-of-job interactive-user launcher.

A VDD-only live acceptance keeps the app enabled, exercises status and duplicate startup, and observes a real six-minute interval with zero renderer launches and no background takeover. It must not be reported as successful physical-screen animation. With the physical main powered on, separately observe native moving pixels over The Green River or its fallback at the real 360-second threshold, input exit, reconnect/mixed-DPI behavior, a real remote client and natural login/reboot. A valid process or HWND is not proof of moving pixels; unperformed observations remain explicitly unverified.

The project does not redistribute Microsoft components. It does not alter native collision behavior or guarantee OLED burn-in prevention. Display-off timers, brightness and hardware panel maintenance remain independent. Machine-specific evidence, screenshots, snapshots and original settings stay outside this public repository.
