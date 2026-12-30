# 仅用于已连接开发样机（REV 0100）的本地验收，不是通用设备测试。
param([string]$Exe = (Join-Path $PSScriptRoot '..\tools\MANTELLO-USB.exe'))
$ErrorActionPreference = 'Stop'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpf=Join-Path $fx 'WPF'
$testRoot = Join-Path $PSScriptRoot ('usb-' + (Get-Date -Format 'yyyyMMdd-HHmmssfff'))
New-Item -ItemType Directory -Path $testRoot |Out-Null
& "$fx\csc.exe" /nologo /optimize+ /platform:x64 /target:exe "/out:$testRoot\Inspect.exe" "/reference:$wpf\PresentationCore.dll" "/reference:$wpf\WindowsBase.dll" "/reference:$wpf\PresentationFramework.dll" "/reference:$fx\System.Xaml.dll" (Join-Path $PSScriptRoot 'VerifyIdentify.cs')
if($LASTEXITCODE -ne 0){throw 'Inspection build failed'}
$p=Start-Process -FilePath "$testRoot\Inspect.exe" -ArgumentList ('"{0}" "{1}"' -f (Resolve-Path -LiteralPath $Exe).Path,"$testRoot\board.png") -WindowStyle Hidden -Wait -PassThru -RedirectStandardError "$testRoot\failure.txt" -RedirectStandardOutput "$testRoot\result.txt"
Get-Content -LiteralPath "$testRoot\result.txt"
if($p.ExitCode -ne 0) {throw (Get-Content -LiteralPath "$testRoot\failure.txt" -Raw)}
Write-Output $testRoot
