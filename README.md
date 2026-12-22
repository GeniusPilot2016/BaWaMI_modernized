<img width="802" height="677" alt="image" src="https://github.com/user-attachments/assets/2e058b94-a8b3-4e94-b889-f35573f7b178" />

# BaWaMI Modernized

**A modern reimplementation of Robbi-985 (SomethingUnreal)'s BaWaMI — Basic Waveform MIDI Software Synthesizer.**

[![GitHub stars](https://img.shields.io/github/stars/GeniusPilot2016/BaWaMI_modernized?style=social)](https://github.com/GeniusPilot2016/BaWaMI_modernized/stargazers)
[![Downloads](https://img.shields.io/github/downloads/GeniusPilot2016/BaWaMI_modernized/total?style=flat-square)](https://github.com/GeniusPilot2016/BaWaMI_modernized/releases)
[![License](https://img.shields.io/github/license/GeniusPilot2016/BaWaMI_modernized?style=flat-square)](https://github.com/GeniusPilot2016/BaWaMI_modernized/blob/main/LICENSE)
[![Top language](https://img.shields.io/github/languages/top/GeniusPilot2016/BaWaMI_modernized?style=flat-square)](https://github.com/GeniusPilot2016/BaWaMI_modernized)
[![Last commit](https://img.shields.io/github/last-commit/GeniusPilot2016/BaWaMI_modernized?style=flat-square)](https://github.com/GeniusPilot2016/BaWaMI_modernized/commits/master)
[![Issues](https://img.shields.io/github/issues-raw/GeniusPilot2016/BaWaMI_modernized?style=flat-square)](https://github.com/GeniusPilot2016/BaWaMI_modernized/issues)
[![PRs](https://img.shields.io/github/issues-pr/GeniusPilot2016/BaWaMI_modernized?style=flat-square)](https://github.com/GeniusPilot2016/BaWaMI_modernized/pulls)
[![GitHub forks](https://img.shields.io/github/forks/GeniusPilot2016/BaWaMI_modernized?style=social)](https://github.com/GeniusPilot2016/BaWaMI_modernized/network/members)
[![Alpha](https://img.shields.io/badge/status-alpha-orange?style=flat-square)](https://github.com/GeniusPilot2016/BaWaMI_modernized/releases)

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
