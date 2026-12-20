// BaWaMI-modernized - Vibecoded remake of Robbi-985's (aka SomethingUnreal's) original BaWaMI (Basic Waveform MIDI Software Synthesizer).
// Copyright (C) 2026 GeniusPilot2016
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.

using System.IO;
using System.Text.Json;
using Bawami.Engine;
namespace Bawami;
public sealed record AppSettings
{
    public int Backend {get;set;}
    public string SoundDevice {get;set;}="Default sound device";
    public string InputDevice {get;set;}="Disabled";
    public string OutputDevice {get;set;}="Disabled";
    public int Latency {get;set;}=93;
    public int Buffers {get;set;}=3;
    public double Gain {get;set;}=.88;
    public bool Loop {get;set;}=true;
    public int Slice {get;set;}=4;
    public int Cycle {get;set;}=30;
    public double Minimum {get;set;}=PitMath.LowestNoteHz(36);
    public int MinWaveCycles {get;set;}=2;
    public bool CpuWarning {get;set;}=true;
    public double Cutoff {get;set;}=.65;
    public int Fps {get;set;}=30;
    public bool AutoPlay {get;set;}=true;
    public bool ClearMute {get;set;}=true;
    public bool ClearOverrides {get;set;}=true;
    public bool EchoInput {get;set;}
    public bool SendFile {get;set;}=true;
    public bool SendSysEx {get;set;}=true;
    public bool ShowScope {get;set;}=true;
    public int DisplayMode {get;set;}=1;
    public bool Stabilize {get;set;}
    public bool PreferFps {get;set;}
    public bool CustomVelocity {get;set;}
    public double VelocityCurve {get;set;}=.5;
    public bool CustomMap {get;set;}
    public int[] ChannelMap {get;set;}=Enumerable.Range(0,16).ToArray();
    public bool ResetAtStart {get;set;}
    public int ResetType {get;set;}
    public EngineOptions Engine {get;set;}=new();
    static string FilePath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"BaWaMI-WPF","settings.rev134.json");
    public static AppSettings Load(){try{var s=JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath))??new();if(s.ChannelMap==null||s.ChannelMap.Length!=16)s.ChannelMap=Enumerable.Range(0,16).ToArray();s.Minimum=PitMath.CanonicalMinimum(s.Minimum);return s;}catch{return new();}}
    public void Save(){Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);File.WriteAllText(FilePath,JsonSerializer.Serialize(this,new JsonSerializerOptions{WriteIndented=true}));}
}
