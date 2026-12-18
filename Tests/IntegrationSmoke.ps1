param(
    [Parameter(Mandatory=$true)][string]$GamePath,
    [string]$Compiler,
    [string]$WorkPath = (Join-Path ([IO.Path]::GetTempPath()) 'RelicLedger-IntegrationSmoke')
)
$ErrorActionPreference='Stop'
$dotnetExe=(Get-Command dotnet.exe -ErrorAction Stop).Source
$project=Split-Path $PSScriptRoot -Parent
$gameData=Join-Path $GamePath 'data_sts2_windows_x86_64'
$mod=Join-Path $project 'dist\RelicLedger\RelicLedger.dll'
if(-not (Test-Path -LiteralPath $mod)){ throw 'Build RelicLedger before running the integration smoke.' }
if(-not $Compiler){
    $sdkDirectory=Join-Path (Split-Path $dotnetExe) 'sdk'
    $sdk=Get-ChildItem -LiteralPath $sdkDirectory -Directory -ErrorAction SilentlyContinue |
        Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'Roslyn\bincore\csc.dll') } |
        Sort-Object { try { [version]($_.Name.Split('-')[0]) } catch { [version]'0.0' } } | Select-Object -Last 1
    if($sdk){$Compiler=Join-Path $sdk.FullName 'Roslyn\bincore\csc.dll'}
}
if(-not $Compiler -or -not (Test-Path -LiteralPath $Compiler)){ throw 'Pass -Compiler with the path to Roslyn csc.dll.' }
New-Item -ItemType Directory -Path $WorkPath -Force | Out-Null
$WorkPath=(Resolve-Path -LiteralPath $WorkPath).Path
$references=Get-ChildItem -LiteralPath $gameData -Filter '*.dll' | Where-Object {
    try { [Reflection.AssemblyName]::GetAssemblyName($_.FullName) | Out-Null; $true } catch { $false }
} | ForEach-Object { '/reference:"'+$_.FullName+'"' }
$output=Join-Path $WorkPath 'IntegrationSmoke.dll'
$response=Join-Path $WorkPath 'compile.rsp'
@('/nologo','/target:exe','/optimize+','/nullable:enable','/langversion:11','/nostdlib+',('/out:"'+$output+'"'))+
    $references+('/reference:"'+$mod+'"')+('"'+(Join-Path $PSScriptRoot 'IntegrationSmoke.cs')+'"')+
    ('"'+(Join-Path $PSScriptRoot 'EffectCases.cs')+'"')+('"'+(Join-Path $PSScriptRoot 'CheckpointCases.cs')+'"')+
    ('"'+(Join-Path $PSScriptRoot 'MerchantCases.cs')+'"')+('"'+(Join-Path $PSScriptRoot 'WalletCases.cs')+'"')+
    ('"'+(Join-Path $PSScriptRoot 'OrbCases.cs')+'"')+('"'+(Join-Path $PSScriptRoot 'CharacterCases.cs')+'"')+
    ('"'+(Join-Path $PSScriptRoot 'FoolCases.cs')+'"')+
    ('"'+(Join-Path $PSScriptRoot 'EfficiencyCases.cs')+'"')+('"'+(Join-Path $PSScriptRoot 'RestHealingCases.cs')+'"') |
    Set-Content -LiteralPath $response -Encoding utf8
& $dotnetExe $Compiler "@$response"
if($LASTEXITCODE -ne 0){ throw 'Integration smoke compilation failed.' }
Copy-Item -LiteralPath $mod -Destination (Join-Path $WorkPath 'RelicLedger.dll') -Force
# Use the game's self-contained .NET9 runtime through its existing deps/runtimeconfig.
& $dotnetExe exec --runtimeconfig (Join-Path $gameData 'sts2.runtimeconfig.json') --depsfile (Join-Path $gameData 'sts2.deps.json') $output
if($LASTEXITCODE -ne 0){ throw 'Integration smoke failed.' }
