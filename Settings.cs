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
    // These are initial defaults for a fresh copy. Loaded user settings may of course differ.
    public string Skin {get;set;}="Default";
    public string Language {get;set;}="en";
    public MotorConfig Motors {get;set;}=new();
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
    public static AppSettings Load(){try{var s=JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath))??new();s.Engine??=new();if(s.Engine.Safety==null)s.Engine=s.Engine with{Safety=new()};if(s.ChannelMap==null||s.ChannelMap.Length!=16)s.ChannelMap=Enumerable.Range(0,16).ToArray();s.Minimum=PitMath.CanonicalMinimum(s.Minimum);return s;}catch{return new();}}
    public void Save(){Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);File.WriteAllText(FilePath,JsonSerializer.Serialize(this,new JsonSerializerOptions{WriteIndented=true}));}
}

public sealed record MotorCalibration(int Low=90,int High=480,int LowHz=219,int HighHz=1364)
{
    public bool Valid=>Low>=0&&Low<High&&High<=511&&LowHz>0&&LowHz<HighHz&&HighHz<=20000;
    public int Frequency(int speed)=>speed==0||!Valid?0:(int)Math.Round(LowHz+(speed-Low)*(HighHz-LowHz)/(double)(High-Low));
    public int Speed(double hz){
        if(!Valid||hz<=0||!double.IsFinite(hz))return 0;
        while(hz<LowHz)hz*=2;
        while(hz>HighHz)hz/=2;
        return Math.Clamp((int)Math.Round(Low+(hz-LowHz)*(High-Low)/(HighHz-LowHz)),Low,High);
    }
}
public sealed record MotorConfig
{
    public string Port {get;init;}="";
    public MotorCalibration A {get;init;}=new();
    public MotorCalibration B {get;init;}=new();
    // 0 = off, -1 = automatic, 1..16 = MIDI channel.
    public int Dc0 {get;init;}
    public int Dc1 {get;init;}
    public int Step0 {get;init;}
    public int Step1 {get;init;}
    public int Route(int i)=>i switch{0=>Dc0,1=>Dc1,2=>Step0,_=>Step1};
    public MotorConfig Assign(int i,int channel)=>i switch{
        0=>this with{Dc0=channel},1=>this with{Dc1=channel},
        2=>this with{Step0=channel},_=>this with{Step1=channel}};
}
