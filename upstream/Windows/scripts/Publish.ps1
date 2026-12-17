param([ValidateSet('win-x64','win-arm64')][string]$Runtime='win-x64', [string]$Output)
$ErrorActionPreference = 'Stop'
$project = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$architecture = $Runtime -replace '^win-', ''
if (!$Output) { $Output = Join-Path $project "outputs/AeroScout-Windows-$architecture" }
if ((Test-Path $Output) -and (Get-ChildItem -Force $Output)) { throw 'Choose an empty output directory.' }
dotnet test (Join-Path $project 'Windows/Goggles3.Multi.Tests') -c Release
if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
# AeroScout: scanner tests (run on CPU).
dotnet test (Join-Path $project '../tests/AeroScout.Vision.Tests') -c Release
if ($LASTEXITCODE -ne 0) { throw 'Scanner tests failed.' }
dotnet publish (Join-Path $project 'Windows/Goggles3.Windows') -c Release -r $Runtime --self-contained true -p:DebugType=None -o $Output
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Copy-Item (Join-Path $project "Windows/third_party/ffmpeg-$architecture/ffmpeg.exe") $Output
Copy-Item (Join-Path $project 'LICENSE') $Output
Copy-Item (Join-Path $project "LICENSE-MIT-legacy.txt") $Output
Copy-Item (Join-Path $project "LICENSING.md") $Output
Copy-Item (Join-Path $project 'Windows/README.md') $Output
Copy-Item (Join-Path $project 'Windows/LEEME.md') $Output
Copy-Item (Join-Path $project 'Windows/Multi-NOTICES.md') (Join-Path $Output 'THIRD_PARTY_NOTICES.md')
$licenses = Join-Path $Output 'Licenses'
New-Item -ItemType Directory -Force $licenses | Out-Null
Copy-Item (Join-Path $project "Windows/third_party/ffmpeg-$architecture/COPYING.LGPLv2.1") $licenses
# AeroScout: detection model license, the DirectML debug layer we do not need, and the one-click USB/firewall fix.
Copy-Item (Join-Path $project '../models/LICENSE-YOLOX.txt') $licenses
Remove-Item (Join-Path $Output 'DirectML.Debug.*'), (Join-Path $Output 'DirectML.pdb'), (Join-Path $Output 'onnxruntime.lib') -ErrorAction SilentlyContinue
Copy-Item (Join-Path $project '../tools/windows/Fix-LiveView.cmd') $Output
Copy-Item (Join-Path $project '../tools/windows/Fix-LiveView.ps1') $Output
Copy-Item (Join-Path $project '../docs/scanning.md') (Join-Path $Output 'AeroScout-README.md')
$nuget = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget/packages' }
$version = ([xml](Get-Content (Join-Path $project 'Windows/Studio.props') -Raw)).Project.PropertyGroup.RuntimeFrameworkVersion
$runtimeRoot = Join-Path $nuget "microsoft.netcore.app.runtime.$Runtime/$version"
$desktopRoot = Join-Path $nuget "microsoft.windowsdesktop.app.runtime.$Runtime/$version"
Copy-Item (Join-Path $runtimeRoot 'LICENSE.TXT') (Join-Path $licenses 'DotNET-LICENSE.txt')
Copy-Item (Join-Path $runtimeRoot 'THIRD-PARTY-NOTICES.TXT') (Join-Path $licenses 'DotNET-THIRD-PARTY-NOTICES.txt')
Copy-Item (Join-Path $desktopRoot 'LICENSE') (Join-Path $licenses 'WPF-LICENSE.txt')
Compress-Archive -Path $Output -DestinationPath "$Output.zip" -Force
Get-FileHash "$Output.zip" -Algorithm SHA256
