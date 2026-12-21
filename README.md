# BaWaMI WPF for Windows x64

Extract the full folder, install the .NET 11 x64 SDK, then run **Build and Run.cmd**. The first build needs NuGet access. Leave **Data** alongside the published application.

## Rev134 comparison

The source archive was BaWaMI_rev134_release(5).7z, SHA-256 3d3481ba7996f94cb32fe6fe957582788437910091be0979bfb644a0b34cd5f0. Run **python Tools/CompareRev134.py assets** to check 1,578 unmodified files. This count includes the release's Ogg Vorbis encoder, libraries and license in Data/tools. The original executables, legacy runtime and drivers, FMOD, TAL Chorus, font registration and unused tools are excluded.

Right-click the background to convert a song to WAV or OGG. Standard export uses 128 voices, stereo 44.1 kHz PCM and a two-second tail. OGG uses quality 6. Stop discards temporary files. Batch exports replace the destination on success. Advanced WAV options retains the additional output options. The All overrides submenu copies and loads the original channel arguments. Clipboard loading accepts channel parameters only and applies them on top of the current settings.

The five tuning switches control master, channel, scale/octave, single-note and bulk tuning. SysEx pan zero enables a separate random pan per note. MIDI CC10 zero still pans hard left. Open Tools/SysEx-display-check.mid for an eleven-second silent LCD demonstration.

## Command line examples

~~~text
BaWaMI.exe /nosave /playnow 2 /seek 6500ms "C:\Music\song.mid"
BaWaMI.exe /nosave /oci 2 028_008_001 /multimute 49ef "C:\Music\song.mid"
BaWaMI.exe /writewavonly [C:\Music\song.wav] "C:\Music\song.mid"
BaWaMI.exe /writeoggonly 6 [C:\Music\song.ogg] "C:\Music\song.mid"
BaWaMI.exe /nosave /pcspk /nosound /pitdump 4 600 1d00 "C:\Music\song.mid"
~~~

Use /playnow with 0, 1 or 2. /seek accepts MM:SS.CC, milliseconds or message percentage. Supported switches also include /new, /loop, /mastervol, /stereowidth, /maxdetune, /maxnumoscs, /8bitmix, /usefilters, /useeffects, /useretro, /useglitches, /guifps, /ocv, /oce, /ocr, /occ and /ocp. /pitdump writes pitdump.bin beside the executable on speaker shutdown. Every launch creates its own process. /nosound alone uses a silent MIDI clock. The PC speaker and sound card remain separate output modes.

## Verification and remaining differences

Run **dotnet run --project Tests/PlaybackTests.csproj** with the .NET 8 runtime and a compatible SDK. Run **Tools/Check-Exports.ps1** after publishing for WAV and OGG checks. These checks have not been run in the packaging environment.

The original release provides compiled VB6 programs. Resource equality does not establish pixel or sample equality. The WPF layout, synthesizer, hardware scheduling and Arduino protocol are reconstructions. Some original command-line features including console streaming, invisible playback and translator mode are absent. Settings use JSON. The encoder is the historical Windows binary supplied in the archive. Keep its libraries together.

## Sound-card percussion

MIDI channel 10 defaults to percussion in both NAudio and the physical speaker. Ordinary bank/program setup preserves the default. Its instrument menu allows switching to tone mode and back, as on the other channels. Explicit GS/XG part-mode commands and clipboard overrides are supported. Manual mode overrides take precedence until cleared. New files restore the default when the existing Clear Overrides setting is enabled.


The sound-card mixer uses a dedicated percussion gain of 0.50 (previously 0.18), about +8.9 dB before soft limiting. Filtered snares, hats, cymbals, claps, shakers and triangles also have adjusted strike levels. The melodic gain, MIDI controllers, master volume, percussion mapping, and physical speaker implementation are unchanged. The new levels are calibrated estimates because the original VB6 output was not available for recording comparison. PlaybackTests includes checks for audible output, velocity, volume, expression and pan in both filtered and retro modes.


NAudio playback and WAV export share the 44.1 kHz renderer in Engine/SoundCardPercussion.cs. The PC speaker retains its separate PIT renderer. Use Sound system → Use filters for the filtered drum sounds. Use retro percussion switches the kicks to unfiltered square sweeps and reduces the noise update rate for snares. Settings persist across builds.

The sound-card renderer uses the Rev134 manual's sweep starts, filter frequencies and instrument groups. For normal kicks it follows the later filtered-square description in the release history. Toms respond to velocity. Cabasa and shaker rise in volume. Pan is captured at the strike, along with pitch bend for hats and cymbals. TONE mappings still use the instrument file renderer.

The original envelope constants, sweep endpoints, resonance, sample holds and instrument levels are estimates. Exact audio matching requires comparison against a Rev134 recording with the same MIDI and settings.

## Arduino and PC speaker revision

The separate Waveform / levels window was removed. The player retains per-channel waveform display and Configuration retains both previews.

### Arduino Uno R3

1. Open Arduino/BaWaMIMotors/BaWaMIMotors.ino in Arduino IDE and upload it to an Uno R3. Close Serial Monitor.
2. Use **external motor drivers** with their own suitable motor supply and a common logic ground. D5 and D6 are PWM logic outputs for DC drivers 0 and 1. D8 and D9 are STEP logic outputs for stepper drivers 0 and 1. Set direction, enable and current limits on the drivers. Never power motor windings from I/O pins. Stopping pulses does not remove stepper holding current.
3. Under Configuration → Arduino, select the COM port and click Connect. The app requests BWM1 identification at 115200 baud. Connection is manual on each launch. Routing and calibration are saved.
4. With playback stopped, choose DC motor 0 or 1, click Calibrate, and slowly raise Speed. Use the lower and upper Set buttons to record two speeds and enter their measured frequencies in Hz. Click Stop. Defaults are 90 at 219 Hz and 480 at 1364 Hz. Speed spans 0 to 511, scaled to 8-bit PWM. Select a safe range for your motor. The displayed frequency is an estimate from the two points.
5. Right-click a MIDI channel and choose Arduino to assign a motor. Right-click the player background for automatic routing or Disable motor routing. Auto selects up to two sounding non-drum channels per pair, in MIDI channel order. The latest held note on each channel controls pitch. DC output folds pitches into the calibration range. Stepper outputs use up to 4000 pulses per second. Disconnect stops serial output.

The companion protocol uses ASCII lines terminated by LF. The host sends BWM? and expects BWM1. Each frame is M followed by two PWM values and two step rates separated by spaces. The board zeros all four outputs after 300 ms without a valid frame. This is a new protocol for this WPF port. Compatibility with historical Arduino firmware is unknown.

### Physical speaker

Enable **Configuration → PC speaker → Use PC speaker** with PawnIO installed. Play a MIDI file or use live MIDI. Channel 10 starts in percussion mode. Click an instrument name to switch another channel to **Percussion mode**. Mute a drum channel to silence it. **Sound system → Use retro percussion** selects plain square kicks and coarser snare noise.

The speaker gives percussion priority over melodies. Kicks and toms use falling timer pitches. Noise percussion uses direct pulses. As in the original PC speaker selection, notes 46, 51, 53 and 59 are skipped.

This version intentionally changes how the speaker plays side stick (37), tambourine (54), agogos (67 and 68), claves (75), woodblocks (76 and 77), triangles (80 and 81), jingle bell (83) and castanets (85). It uses short, decaying pulse patterns to avoid a sustained high beep. The MC-500 effects (22 and 23) still beep by design. The NAudio renderer and the files in Data/percmap are unchanged.

Play Tests/BaWaMI-PC-Speaker-Hits.mid with the PC speaker enabled and looping off. It plays the 11 changed notes in the order listed above, one per second, starting at 0.5 seconds. Each marker identifies the MIDI note. The pulse patterns are approximations and hardware timing can affect their sound.

Run the playback checks with `dotnet run --project Tests/PlaybackTests.csproj`. The speaker routing tests do not open the driver.

## Launch this revision on Windows

Extract the whole ZIP to a writable folder. Install the .NET 11 x64 SDK and allow NuGet restore. Double-click **Build and Run.cmd**. After the initial build, launch **publish/BaWaMI.exe** directly. Repeat the build after source edits. The physical speaker module is included in this source package.

The two compact monitor windows use the Rev134 screenshots as layout references. The Sound Channels table shows the first 24 slots. Sample Rate is a calculated playback equivalent since NAudio outputs at 44.1 kHz. The MIDI log is polled from the last 4096 messages and can miss events if the UI stalls during dense playback. The channel filter uses the CC 74 table in info.txt (400 Hz to about 11 kHz). The modulation preview and audio use a shared normalized half-sine. Runtime parity with the VB6 executable has not been verified.

<img width="642" height="542" alt="image" src="https://github.com/user-attachments/assets/06c708d7-821f-492c-9133-38be02b1571f" />

# BaWaMI Modernized

**A modern reimplementation of Robbi-985 (SomethingUnreal)'s BaWaMI — Basic Waveform MIDI Software Synthesizer.**

> [!WARNING]
> **Early Development**
>
> BaWaMI Modernized is currently in early development. Features may be incomplete, experimental, unstable, or subject to change. Expect bugs and missing functionality.

## Rev134 resource restoration

This workspace copy restores 1,572 original skin, preset, percussion, font, and language resource files byte for byte from the user-provided BaWaMI revision 134 release. The main window keeps the original 640×510 client layout and original artwork; the system title bar uses the requested Windows-native caption. Playback labels use Microsoft Sans Serif. The title is “BaWaMI” before loading and “BaWaMI - filename.mid” after loading.

The original executable is not used. WPF rendering and the NAudio/PawnIO engine are reimplementations, so matching all rendered pixels and every sound sample to the original program is not established. The supplied archive contained a compiled VB6 release, not its source.

## About

**BaWaMI Modernized** is an independent, modern reimplementation of BaWaMI (Basic Waveform MIDI Software Synthesizer), originally created by **Robbi-985**, also known as **SomethingUnreal**.

The goal of this project is to bring the original BaWaMI experience to modern Windows systems while preserving its distinctive interface, recognizable visual identity, and MIDI synthesizer functionality.

Rather than simply wrapping or modifying the original executable, this project recreates the application using modern technologies, with a newly implemented audio engine, MIDI handling, configuration system, and user interface.

The project aims to preserve what made the original BaWaMI special while making it more maintainable and accessible on modern systems.

## Technology

BaWaMI Modernized is built using:

| Technology | Purpose |
|---|---|
| C# | Main application and synthesizer implementation |
| .NET | Application runtime and framework |
| WPF | Windows user interface |
| NAudio | Audio playback, MIDI handling, and WAV output |
| XAML | User interface definitions |
| PowerShell | Build automation |
| PawnIO | Optional low-level hardware I/O and PC speaker support |

The application currently targets 64-bit Windows.

## Requirements

To build the project, you will need:

- Windows 10 or newer (64-bit).
- A compatible .NET SDK supporting the project's target framework.
- NuGet package access for dependency restoration.
- Git (recommended).

Visual Studio 2022 or newer with the appropriate .NET desktop development components is recommended, although the project can also be built through the command line.

## Building from Source

1. Clone the repository:

   ```bash
   git clone https://github.com/GeniusPilot2016/BaWaMI_modernized.git
   ```

2. Navigate to the project directory:

   ```bash
   cd BaWaMI_modernized
   ```

3. Restore dependencies:

   ```bash
   dotnet restore BaWaMI.csproj
   ```

4. Build the project:

   ```bash
   dotnet build BaWaMI.csproj -c Release
   ```

5. Run the application:

   ```bash
   dotnet run --project BaWaMI.csproj
   ```

### Publishing

To create a self-contained Windows x64 build:

```bash
dotnet publish BaWaMI.csproj -c Release -r win-x64 --self-contained true -o publish
```

Keep the entire published output directory together. The `Data` directory and its contents must remain alongside the application.

A PowerShell build script (`Build.ps1`) is also provided in the repository.

## Optional: Physical PC Speaker Output

BaWaMI Modernized uses **PawnIO** for its optional physical PC speaker output functionality.

Unlike the original approach of using InpOut32, this implementation uses PawnIO as its low-level hardware I/O interface.

PawnIO provides the infrastructure required for communication with supported hardware through its driver and modules.

### Requirements

- The official signed PawnIO driver.
- A compatible PawnIO PC speaker module (`PcSpeaker.bin`).
- Compatible hardware and appropriate system permissions.

The module can be placed at:

```text
Modules/PcSpeaker.bin
```

When present, the module is embedded into the application during compilation.

**Important:**

- PawnIO is optional.
- Regular NAudio audio output does not require PawnIO.
- InpOut32 is not used by BaWaMI Modernized.
- Do not disable Windows driver signature enforcement or use unofficial driver workarounds.

For more information, visit the [PawnIO project](https://pawnio.eu/).

## Project Structure

The repository is organized into several main directories:

```text
BaWaMI_modernized/
├── Assets/       # Application artwork and resources
├── Data/         # Presets, instruments, and supporting data
├── Engine/       # Audio and MIDI engine components
├── Modules/      # Optional external modules
├── Tests/        # Test projects and regression tests
├── Tools/        # Development and verification utilities
├── App.xaml      # Application entry point
├── MainWindow.xaml
├── BaWaMI.csproj
├── Build.ps1
└── README.md
```

## Development Status and Limitations

This project is still under active development. Although substantial functionality has been implemented, there are areas that require further work.

Some known limitations include:

- The original synthesizer's exact DSP algorithms have not been fully recovered.
- Some waveform, filter, percussion, and effects behavior is approximated.
- Advanced GS/XG and System Exclusive functionality may be incomplete.
- Some configuration options are not yet functional.
- Arduino motor output requires the matching BWM1 sketch in this package.
- Additional skins and localization support are incomplete.
- Some interface elements and dialogs may differ from the original.
- MIDI compatibility and playback behavior require further testing.
- Physical PC speaker output requires additional hardware and driver setup.

The project is a clean reimplementation rather than a source-level port of the original VB6 application. Exact compatibility with every behavior of the original release is not guaranteed.

## Testing and Feedback

Testing is an important part of the development process.

If you encounter a bug, unexpected behavior, audio issue, or MIDI compatibility problem, please report it through the repository's [Issues](https://github.com/GeniusPilot2016/BaWaMI_modernized/issues) page.

When reporting an issue, include:

- Your Windows version.
- The application version or commit you are using.
- A description of the problem.
- Steps to reproduce it.
- Relevant error messages or screenshots, if available.

Contributions, suggestions, bug reports, and testing feedback are welcome!

## Contributing

Contributions are welcome, especially in the following areas:

- MIDI compatibility and correctness.
- Synthesizer accuracy and audio quality.
- Interface restoration and improvements.
- Performance and stability.
- Testing and bug fixes.
- Documentation and usability.

If you would like to contribute, feel free to open an issue or submit a pull request.

## Credits and Acknowledgements

### Original BaWaMI

**Robbi-985 / SomethingUnreal**

Creator of the original Basic Waveform MIDI Software Synthesizer (BaWaMI).

The original application, its distinctive interface, artwork, presets, and associated resources serve as the foundation and inspiration for this project.

### BaWaMI Modernized

**GeniusPilot2016**

Developer of the BaWaMI Modernized reimplementation.

### Third-party Projects

- [NAudio](https://github.com/naudio/NAudio) — .NET audio and MIDI library.
- [PawnIO](https://pawnio.eu/) — Optional low-level hardware I/O support.
- [PawnIO Modules](https://github.com/namazso/PawnIO.Modules) — PawnIO module ecosystem.

Additional acknowledgements belong to their respective authors and maintainers.

## License

BaWaMI Modernized is distributed under the **GNU General Public License v3.0 (GPL-3.0)**.

See [LICENSE.txt](LICENSE.txt) for the complete license text.

Third-party dependencies and original BaWaMI materials remain subject to their respective licensing and attribution requirements.

---

**BaWaMI Modernized — Bringing a classic MIDI synthesizer into the modern era.**
