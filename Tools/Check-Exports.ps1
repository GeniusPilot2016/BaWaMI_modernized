$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$exe = Join-Path $root "publish\BaWaMI.exe"
$midi = Join-Path $root "Tools\SysEx-display-check.mid"
if (!(Test-Path $exe)) { throw "Publish BaWaMI first." }
$work = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))
try {
    foreach ($ext in "wav","ogg") {
        $file = Join-Path $work.FullName "test.$ext"
        $flag = if ($ext -eq "wav") { "/writewavonly" } else { "/writeoggonly 6" }
        $process = Start-Process -FilePath $exe -ArgumentList "/nosave $flag ""[$file]"" ""$midi""" -Wait -PassThru
        if ($process.ExitCode -ne 0) { throw "$ext conversion failed with exit code $($process.ExitCode)" }
        $bytes = [IO.File]::ReadAllBytes($file)
        $header = if ($ext -eq "wav") { "RIFF" } else { "OggS" }
        if ($bytes.Length -le 44 -or [Text.Encoding]::ASCII.GetString($bytes,0,4) -ne $header) {
            throw "Invalid $ext output."
        }
        Write-Output "$ext export passed"
    }
} finally {
    Remove-Item -LiteralPath $work.FullName -Recurse -Force
}
