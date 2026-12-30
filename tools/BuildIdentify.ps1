$ErrorActionPreference = 'Stop'
$base = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpf = Join-Path $base 'WPF'
$root = Split-Path -Parent $PSScriptRoot
$version = [regex]::Match((Get-Content -LiteralPath "$root\Brand.cs" -Raw),'const string Version = "([0-9.]+)"').Groups[1].Value
if(!$version){throw 'Missing version'}
$metadata = Join-Path $PSScriptRoot 'IdentifyVersion.g.cs'
@"
[assembly:System.Reflection.AssemblyVersion("$version.0")]
[assembly:System.Reflection.AssemblyTitle("MANTELLO USB")]
"@ | Set-Content -LiteralPath $metadata -Encoding UTF8
$output = Join-Path $PSScriptRoot 'MANTELLO-USB.exe'
$icon = @()
if (Test-Path "$root\Cape.ico") { $icon = @("/win32icon:$root\Cape.ico") }
& "$base\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /utf8output "/out:$output" "/reference:$wpf\WindowsBase.dll" "/reference:$wpf\PresentationCore.dll" "/reference:$wpf\PresentationFramework.dll" "/reference:$base\System.Xaml.dll" @icon "$root\BoardIdentity.cs" "$root\IdentifyWindow.cs" "$PSScriptRoot\Identify.cs" $metadata
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Write-Output "Built: $output"
