Place your official signed PcSpeaker.bin in this project directory:
    Modules/PcSpeaker.bin

The project automatically embeds it as:
    BaWaMI.Wpf.Modules.PcSpeaker.bin

The app loads the exact signed bytes directly from its assembly into PawnIO.
No file picker, runtime path, disk extraction or loose module is used.
Build without the binary is allowed for NAudio-only use; PC speaker playback
requires adding the binary before compiling. Do not add an empty placeholder.

Source and API: https://github.com/namazso/PawnIO.Modules/blob/main/PcSpeaker.p
Signed modules: https://github.com/namazso/PawnIO.Modules/releases
Driver installer: https://pawnio.eu/
The official PawnIO driver must already be installed. Do not disable signing.
