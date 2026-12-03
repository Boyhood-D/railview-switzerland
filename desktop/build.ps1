param([string]$Output = "../dist/RailView.exe")
$ErrorActionPreference = "Stop"
Push-Location $PSScriptRoot
try {
    $target = [IO.Path]::GetFullPath((Join-Path $PWD $Output))
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
    $compiler = Join-Path $env:WINDIR "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    $options = @("/nologo", "/codepage:65001", "/target:winexe", "/optimize+", "/out:$target",
        "/r:System.Windows.Forms.dll", "/r:System.Net.Http.dll", "/r:System.Web.Extensions.dll", "/r:System.Drawing.dll", "/r:System.IO.Compression.dll",
        "/r:System.IO.Compression.FileSystem.dll", "/r:Microsoft.VisualBasic.dll", "/resource:map.gz,RailView.Map", "RailView.cs", "Schedule.cs", "Geography.cs", "Realtime.cs", "RailNetwork.cs", "DesktopControls.cs", "TrainDetails.cs", "Preferences.cs", "FormationService.cs")
    & $compiler @options "/win32icon:RailView.ico" "/win32manifest:RailView.manifest"
    if ($LASTEXITCODE -ne 0) { throw "RailView compilation failed." }
}
finally { Pop-Location }
