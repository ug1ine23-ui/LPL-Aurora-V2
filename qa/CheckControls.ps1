param(
    [ValidateSet('layers','keys','colors','extra','spin','music','check','dots','orbit','reference','boards','identity','connection')]
    [string[]]$Scenes = @('boards','identity','connection','orbit','layers','keys','colors','extra','spin','music','check','dots')
)
$ErrorActionPreference = 'Stop'
$driver = Join-Path (Split-Path -Parent $PSScriptRoot) 'MANTELLO.exe'
if (!(Test-Path -LiteralPath $driver -PathType Leaf)) { throw '请先运行 Build.ps1' }

# 每次输出放在单独目录，保留上次结果便于对照。
$outputDir = Join-Path $PSScriptRoot ('review-' + (Get-Date -Format 'yyyyMMdd-HHmmssfff'))
New-Item -ItemType Directory -Path $outputDir | Out-Null
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpf = Join-Path $fx 'WPF'
$testExe = Join-Path $outputDir 'Walkthrough.exe'
$references = @(
    "/reference:$wpf\PresentationCore.dll"
    "/reference:$wpf\WindowsBase.dll"
    "/reference:$wpf\PresentationFramework.dll"
    "/reference:$fx\System.Xaml.dll"
    '/reference:System.Windows.Forms.dll'
    '/reference:System.Drawing.dll'
)
& "$fx\csc.exe" /nologo /optimize+ /platform:x64 /target:exe "/out:$testExe" @references (Join-Path $PSScriptRoot 'Walkthrough.cs') (Join-Path $PSScriptRoot 'StripChecks.cs') (Join-Path $PSScriptRoot 'ConnectionChecks.cs') (Join-Path $PSScriptRoot 'IdentityChecks.cs')
if ($LASTEXITCODE -ne 0) { throw '离屏测试程序编译失败' }

foreach ($scene in $Scenes) {
    $log = Join-Path $outputDir "$scene.txt"
    $errors = Join-Path $outputDir "$scene.err"
    $options = @{
        FilePath = $testExe
        ArgumentList = ('"{0}" "{1}" {2}' -f $driver, $outputDir, $scene)
        WindowStyle = 'Hidden'
        WorkingDirectory = $outputDir
        RedirectStandardOutput = $log
        RedirectStandardError = $errors
    }
    $process = Start-Process @options -PassThru -Wait
    if ($process.ExitCode -ne 0) { throw (Get-Content -LiteralPath $errors -Raw) }
    Get-Content -LiteralPath $log -Tail 1
}
Write-Output "截图与过渡帧已保存到 $outputDir"
