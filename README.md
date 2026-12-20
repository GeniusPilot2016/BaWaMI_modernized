# BaWaMI revision 134 — WPF restoration (v12 — MS Sans Serif playback labels)

A new native x64 WPF implementation of Robbi-985 / SomethingUnreal's BaWaMI, based on the user-provided revision 134 release. The user confirmed that Robbi-985 gave permission to reproduce the original interface.

This version restores the original Default skin artwork, rather than presenting a redesigned mixer:
- Original 640×480 bitmap background with channel numbers and meter legend, native Windows title bar with the original BaWaMI application icon replacing the original 640×10 custom title strip, original progress-bar bitmaps, playback/rewind/stop/configuration icons.
- Original 640×510-DIP fixed client composition (the native Windows caption is outside the client area), staggered 8+8 channel groups, yellow frames, pitch/modulation/pan indicators, red note level, blue volume/expression/aftertouch indicators, instrument name links, right-click menus, playback transport and Loop/Open controls. No modern menu strip or branded redesign.
- GM instrument categories and bank-variation submenus, selectable instruments, percussion mode, mute, volume and expression locks.
- Configuration rebuilt from the nine revision 134 screenshots at 125% DPI, using a fixed 520×400 DIP client canvas and original two-row tab arrangement. Original tab labels and bitmap icons: Sound system, Interface, MIDI params, Mod shape, MIDI in, MIDI out, Instruments, PC speaker, Arduino. Classic-style controls, original labels where practical, reload/reset and help areas.
- Dedicated internal sound/MIDI channel view, MIDI message view, waveform view, reverb/chorus overrides, preset library, WAV export dialog.
- Original supplied presets and percussion remap files and original English caption/tooltip resources included.

No original executable or legacy system DLL is included. The supplied mikachan-puchi TTC font, original configuration icons and channel map bitmap are included. Classic control templates reproduce the old checkboxes, radio buttons and trackbars. Native Windows title bars, font rasterization, drop-downs and small adjustments may still differ from the screenshot.

## Build on Windows

.NET 8 SDK x64 and NuGet access required. Visual Studio 2022 with .NET desktop development is optional. Open BaWaMI.Wpf.sln and build/run (F5).

PowerShell:
    dotnet restore
    dotnet run --project BaWaMI.Wpf.csproj

Self-contained Windows x64 publish:
    dotnet publish BaWaMI.Wpf.csproj -c Release -r win-x64 --self-contained true -o publish

Keep the entire publish folder together. Build.ps1 is also available (-SelfContained).
The Data folder containing original bitmap skin and presets must remain beside BaWaMI.Wpf.exe.

## Output backends

- NAudio 2.2.1: stereo PCM16 44.1 kHz WaveOutEvent (float synthesis converted to PCM16 on output) for sound-card playback; WinMM MIDI input/output and WAV writing.
- PawnIO physical PC speaker: official signed PcSpeaker module's ioctl_batch API; PIT divisor and PPI gate operations; note time slicing with full-cycle duration, minimum duration/wave cycles, octave fold and envelope/volume/expression cutoff. No Windows Beep fallback, InpOut, or FMOD.
- Install the official signed driver from https://pawnio.eu/ . Obtain a compatible signed PcSpeaker.bin from https://github.com/namazso/PawnIO.Modules/releases and place it at **Modules/PcSpeaker.bin** inside the source project before building. MSBuild embeds it with the fixed manifest resource name `BaWaMI.Wpf.Modules.PcSpeaker.bin`. Enable Use PC speaker in Configuration; the resource is loaded into PawnIO directly from the assembly, with no file picker, setting, loose runtime file or extraction. The binary is optional at build time for NAudio-only use; the PC speaker checkbox reports a missing resource if it was not included. The module API referenced is https://github.com/namazso/PawnIO.Modules/blob/main/PcSpeaker.p . Compatible signed module binary is not bundled, and its availability in a particular release was not verified here. Hardware support and permissions are required. Do not disable signature enforcement. Forced termination can prevent speaker cleanup; normal stop/disposal silences it.

## Controls

- Click instrument to open category / program / variant menu; right-click empty area for original-style menus. Click note meter to mute; click and drag volume/expression bar to lock; right-click those bars to release locks. Shift applies changes across channels.
- Z rewind, X play, C pause/resume, V stop, Ctrl+O open, Ctrl+Left/Right seek.
- Drop a MIDI file into the main window. Right-click for WAV export, other controls and internal views, or use the configuration button and Interface tab.
- Settings are saved to LocalAppData/BaWaMI-WPF/settings.rev134.json. This intentionally starts with the restored Rev134 defaults, leaving the earlier settings.json untouched. Loop is persisted. Rename the new profile after closing the app to return to these defaults.
- WAV export includes selectable PCM16 or float32, mono/stereo, release tail and current locks/mutes; offline export renders a single linear pass (ignores loop markers).

## v12 changes

- Set the seekbar status text, elapsed time, progress percentage, Loop label and Open button to Microsoft Sans Serif. Instrument and channel labels keep their existing font.

## v11 changes

- Modulation waveform selection and enabling mix-with-shape now reset preview animation to phase zero. The Half-Sine preview consistently starts at the top and draws one descending half-cycle to the bottom with its wrap at the right edge. Turning Animate on also starts from this reference phase. This fixes the shifted/discontinuous preview shown when switching shapes mid-animation.

## v10 changes — byte-for-byte data verification

- Preserved the v9 native title and filename formatting without modification.
- All 1,572 selected original non-executable data files match the supplied Rev134 archive byte for byte. Restored omitted original slider bitmap/icon artwork, alternate preset files, partial Japanese resource files, original documentation, WAV header and the supplied fonts. Thumbs.db caches, original executables, installers and legacy DLL/OCX files are intentionally excluded. Only implemented languages/skins are selectable; copying the data does not imply all original functionality is implemented.
- The manual override sliders now use the original 92×4 rail and 8×16 thumb images, including hover variants, with Alt-click to lock a value. Layout/rasterization of these and other dialogs still requires reference screenshots on Windows.
- PC speaker uses the documented 1,193,180-Hz PIT clock, full-precision frequencies, exact minimum note selection (C3 = 130.81278265 Hz rather than rounded 131 Hz), and allocated sound-channel order rather than ascending frequency for arpeggiation. Duplicate hardware divisors are eliminated and lone/idle notes are polled faster without rewriting unchanged divisors. This is an implementation of documented behavior, not a recovered byte-exact algorithm.
- Added an opt-in runtime PIT trace and a strict Python comparison utility. No additional UI is introduced.

### Exact comparison procedure

Verify the bundled original data: `python Tools/CompareRev134.py assets`.

For screenshots, take original and WPF windows on the same Windows machine, with the same DPI, client dimensions, settings, MIDI position and fonts. Save PNGs, crop the title bar out of both (specify each crop as x y width height). With Pillow installed: `python Tools/CompareRev134.py image original.png wpf.png --original-crop X Y W H --candidate-crop X Y W H`. This compares every RGBA pixel after cropping, not the PNG encodings.

For sound-card synthesis, use the original's `/writewavonly [reference.wav]` command with the same MIDI, settings and 16-bit stereo format. Disable random note detune for the first reproducible test, and use the same value in the WPF app. Render the MIDI in the WPF WAV export and compare: `python Tools/CompareRev134.py wav reference.wav candidate.wav`. This checks PCM frame bytes rather than container metadata; use matching sample rate, channel count and duration.

For PC speaker, original Rev134 supports `BaWaMI.exe /pcspk /nosound /loop 0 /pitdump 4 600 1d00 "test.mid"`. Exit the original after playback and retain pitdump.bin. In PowerShell before starting WPF, set `$env:BAWAMI_PIT_DUMP = "$PWD\wpf-pitdump.bin"`, enable the physical PC speaker, play the same MIDI with the same settings and exit normally. The WPF diagnostic captures the actual last-programmed interval at 4-ms sampling (up to 10 minutes), using the original 1d00 silence sentinel. Compare `python Tools/CompareRev134.py pit pitdump.bin wpf-pitdump.bin`. The optional `--trim-leading-silence` removes independent idle prefixes for diagnostic alignment; do not interpret this as an unmodified exact match. Wall-clock scheduling, end silence, note-switch intervals and direct percussion noise can still differ. The original PIT dump does not capture direct noise percussion.

The compare tool reports precise first difference and returns nonzero for a mismatch. The release supplied is compiled VB6, not source: full pixel and PCM/PIT byte equivalence remains **unverified**. Original reference output or VB6 source is needed to tune the implementation further.

## v9 changes

- Native title is BaWaMI at startup and BaWaMI - filename.mid after loading a MIDI file. Uses the filename including its extension, not the full path. All v8 audio, settings, native title visibility and chrome changes are preserved.

## v8 changes

- Fixed invisible native title text: DWM attribute 36 is caption text color, not the border. Set border (34) and caption (35) to navy and caption text (36) to white. At the time of v8, the title strings were unchanged from the modernized project.
- The credit line remains removed from the client surface. No changes to the default settings, audio engine, or resource location from v7.

## v7 changes

- Based on the supplied BaWaMI-modernized.zip: preserves its native Windows title bar with navy DWM caption/border and removes the credit text from the client top strip. Original authorship remains documented below.
- Factory values verified against the supplied original manual (Data/Original-info.txt, Persistent Options): 88% master, 100% stereo width, ±4 cents detune, 24 simultaneous oscillators, 16-bit mixing, filters/effects on, retro percussion/glitches off, looping on, 30 FPS, Default skin, English. Default CC91/93 are zero. The original configuration file was not supplied; remaining unspecified settings follow the supplied reference screenshots and earlier implementation.
- The configured buffer length is now per queued audio buffer; NAudio DesiredLatency is total across all buffers. Default 4096 frames (~93 ms) per buffer, 3 buffers. This prioritizes reliable playback over low response latency (up to ~279 ms queued audio). 
- External MIDI sends and SysEx now run on a separate bounded queue, not the sound thread; stops/seek flush pending external messages and send all-sound-off. If an external device cannot keep up and the queue overflows, stale messages are discarded and all-sound-off is sent. The internal synth does not drop these MIDI events. The MIDI message monitor records while open.
- Cached channel gains, pan coefficients and chorus delay, interpolated sine table, bounded audio lock duration, non-blocking player snapshots, and a bounded dense-event batch per sample. This avoids repeated costly calculations and lets audio continue while the interface refreshes. The progress bar seeks once on mouse release rather than replaying controller history on every mouse move.
- Controller resets release sustained notes correctly; all-notes-off messages do not revive released voices; invalid or extremely long release tails are terminated (20-second ceiling). Zero MIDI tempos are ignored. Sound output exceptions are reported rather than silently leaving the transport running without audio.
- Run `dotnet run --project Tests/PlaybackTests.csproj -c Release` to check factory defaults, dense event ordering, finite audio, silence after all-sound-off and asynchronous MIDI dispatch. The test and the existing CPU-warning harness require .NET 8. They were not executed in the Linux workspace, which lacks the SDK.

## v6 changes (original release comparison)

The supplied release is byte-for-byte identical to the previous reference.
- CPU warning is driven by actual NAudio buffer render time divided by the audio duration of the buffer. It requires three consecutive buffers at or above 100% of the available time, expires after 10 seconds, and is suppressed while idle, paused, disabled, or using just the physical PC speaker. UI delays and dialogs cannot trigger it by themselves.
- Original RGB colors and widths restored from the included reference bitmap; voice usage separates held / releasing / percussion / free and voice allocation prefers the quietest released/percussion voice before stealing a held note.
- Real multi-oscillator allocation, preset preload outside the audio callback, cached ADSR coefficients, sub-millisecond pitch/filter control updates, velocity-sensitive resonant LPF, channel distortion order, noise sample-holding, automatic modulation and lo-fi glitch approximation. ZUN loop flag and selected MIDI CC/NRPN controls are now functional.
- Original English hover help and native caption retained. PC speaker arpeggio uses distinct eligible frequencies folded into the minimum allowed range.
- Run the standalone regression harness with `dotnet run --project Tests/RealtimeLoadTests.csproj` (requires .NET 8); no NAudio/driver dependency. It tests idle, transient delays, sustained overload, recovery, expiry and reset.

## Engine improvements since v2

Standard MIDI file parser preserves channel, meta and complete SysEx events, includes running status and PPQN tempo changes. MIDI monitor shows those events and actual bytes. Standard GM, basic GS and XG reset support; Roland Sound Canvas LCD text, graphic storage/display and duration messages, channel aftertouch display, RPN bend range/fine/coarse tuning, CC mono/poly and portamento, configurable modulation waveforms, global/section loops, percussion remap/tone files. NAudio engine provides preset-based waveform/ADSR, approximate drum voices, multi-oscillation, low-pass filters, simple reverb and chorus. Physical PC speaker notes are separate from the synthesized output. No support for unsigned-driver workarounds.

## Scope and limitations

This is a clean WPF reimplementation, not a line-for-line port of VB6 because the archive supplied no source code. It recreates the original player artwork and layout but cannot be verified pixel-identical to the original running revision 134. The user supplied revision 134 player and nine configuration screenshots for v4. Their positions and sizes were used as the layout specification. The additional monitor, export and override dialogs still use the v3 reconstruction, since no corresponding revision 134 screenshots were provided.

The original DSP, filter resonance, effects, percussion voices, timing details, advanced GS/XG and microtuning SysEx are approximated or incomplete. Section loops and SysEx support should be tested against real MIDI files. Seek restores controller state but not already-held notes. External MIDI follows render clock and mute locks apply to internal synthesis. PC speaker has monophonic square-wave tones and arpeggiation, not sampled waveform/PCM; no exact physical percussion renderer. Advanced tuning and default reverb/chorus options remain shown disabled. Automatic modulation, selected envelope controls, ZUN loop markers and approximate downsampling for glitches have been implemented in v6. The exact FMOD DSP algorithm, oscillator sample patterns and effect algorithms have not been recovered from the compiled release. Arduino tab is present but integration is deliberately unavailable (original protocol implementation absent). OGG export, additional skins/localization and the full set of advanced MIDI configuration options are not fully implemented. The original English and partial Japanese resources are preserved for reference; language switching remains incomplete.

The environment was Linux, without the .NET SDK, WPF renderer, Windows runtime or PawnIO hardware. Source/XAML structure, resource completeness and ZIP integrity were checked. No claim of successfully compiled EXE or actual Windows playback/visual verification is made. Test on Windows and report errors for follow-up.

## Original authorship

BaWaMI artwork, original preset files, captions and documentation are by Robbi-985 / SomethingUnreal, reproduced from the supplied files upon user's confirmation of permission. NAudio and PawnIO are separately maintained third-party projects, not included as original legacy binaries. Source code generated for this restoration is separate from the original VB6 program.

## Tests on Windows
1. Build, launch, compare original main skin/geometry, open Demo.mid, play/pause/stop/seek and mute.
2. Use instruments/variation menu, channel locks and reverb/chorus override window.
3. Open all configuration tabs and internal monitor windows, apply, close/reopen to check saved settings.
4. Test MIDI files with SysEx LCD, loops and RPN changes, inspect message view.
5. Export linear MIDI file to WAV and verify format.
6. Install official PawnIO, embed your signed module before building, test actual speaker, switch outputs and ensure silence on exit.
