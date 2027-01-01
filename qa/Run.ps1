param([ValidateSet("1.0.9","1.0.15","both")][string]$Version="1.0.15",[string]$OldExe="",[ValidateRange(0,120)][int]$Intervals=0)
$ErrorActionPreference='Stop'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpf=Join-Path $fx 'WPF'
$qa=Join-Path $PSScriptRoot "Bench.exe"
& "$fx\csc.exe" /nologo /optimize+ /platform:x64 /target:exe "/out:$qa" "/reference:$wpf\PresentationCore.dll" "/reference:$wpf\WindowsBase.dll" "/reference:$wpf\PresentationFramework.dll" "/reference:$fx\System.Xaml.dll" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll (Join-Path $PSScriptRoot "Bench.cs")
if($LASTEXITCODE -ne 0){throw 'Offline harness build failed'}
$versions=if($Version -eq 'both'){'1.0.9','1.0.15'}else{$Version}
foreach($v in $versions){
    $inputAssembly=if($v -eq '1.0.9'){$OldExe}else{Join-Path (Split-Path -Parent $PSScriptRoot) "MANTELLO.exe"}
    $out=Join-Path $PSScriptRoot "retest-$v.txt"
    if(!$inputAssembly -or !(Test-Path -LiteralPath $inputAssembly -PathType Leaf)){throw "Missing $inputAssembly"}
    if([Reflection.AssemblyName]::GetAssemblyName($inputAssembly).Version.ToString(3) -ne $v){throw 'Assembly version mismatch'}
    # Launch only the inspection helper, never the driver entry point.
    $proc=Start-Process -FilePath $qa -ArgumentList ('"{0}" "{1}" {2}' -f $inputAssembly,$out,$Intervals) -WindowStyle Hidden -WorkingDirectory $PSScriptRoot -RedirectStandardError "$out.stderr" -PassThru -Wait
    if($proc.ExitCode -ne 0){throw (Get-Content -LiteralPath "$out.stderr" -Raw)}
    Get-Content -LiteralPath $out
}