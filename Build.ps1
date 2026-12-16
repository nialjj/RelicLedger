param([string]$GamePath, [string]$Compiler, [switch]$RunTests, [string]$ScratchDirectory)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$dotnetExe=(Get-Command dotnet.exe -ErrorAction Stop).Source
if(-not $GamePath){
  $steam=Get-ItemPropertyValue 'HKCU:\Software\Valve\Steam' -Name SteamPath -ErrorAction SilentlyContinue
  $roots=@($steam,'C:\Program Files (x86)\Steam') | Where-Object { $_ }
  if($steam -and (Test-Path -LiteralPath (Join-Path $steam 'steamapps\libraryfolders.vdf'))){
    $vdf=Get-Content -LiteralPath (Join-Path $steam 'steamapps\libraryfolders.vdf') -Raw
    $roots+= [regex]::Matches($vdf,'"path"\s+"([^"]+)"') | ForEach-Object { $_.Groups[1].Value.Replace('\\','\') }
  }
  $GamePath=$roots | ForEach-Object { Join-Path $_ 'steamapps\common\Slay the Spire 2' } | Where-Object { Test-Path -LiteralPath (Join-Path $_ 'data_sts2_windows_x86_64\sts2.dll') } | Select-Object -First 1
}
if(-not $GamePath){throw 'Game not found. Run .\Build.ps1 -GamePath "D:\...\Slay the Spire 2"'}
$gameData=Join-Path $GamePath 'data_sts2_windows_x86_64'
if(-not (Test-Path -LiteralPath (Join-Path $gameData 'sts2.dll'))){throw "Game assembly not found in $gameData"}
if(-not $Compiler){
  $sdkDirectory=Join-Path (Split-Path $dotnetExe) 'sdk'
  $sdk=Get-ChildItem -LiteralPath $sdkDirectory -Directory -ErrorAction SilentlyContinue |
    Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'Roslyn\bincore\csc.dll') } |
    Sort-Object { try { [version]($_.Name.Split('-')[0]) } catch { [version]'0.0' } } | Select-Object -Last 1
  if($sdk){$Compiler=Join-Path $sdk.FullName 'Roslyn\bincore\csc.dll'}
}
if(-not $Compiler -or -not (Test-Path -LiteralPath $Compiler)){throw 'Roslyn compiler not found.'}
$stage=Join-Path $PSScriptRoot 'dist\RelicLedger'
$scratch=if($ScratchDirectory){$ScratchDirectory}else{Join-Path ([IO.Path]::GetTempPath()) 'RelicLedger-build'}
New-Item -ItemType Directory -Path $stage,$scratch -Force | Out-Null
$references=Get-ChildItem -LiteralPath $gameData -Filter '*.dll' | Where-Object {
  try { [Reflection.AssemblyName]::GetAssemblyName($_.FullName) | Out-Null; $true } catch { $false }
} | ForEach-Object { '/reference:"'+$_.FullName+'"' }
$sources=Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Core'),(Join-Path $PSScriptRoot 'Game') -Filter '*.cs' | ForEach-Object { '"'+$_.FullName+'"' }
$response=Join-Path $scratch 'compile.rsp'
@('/nologo','/target:library','/optimize+','/nullable:enable','/langversion:11','/nostdlib+','/deterministic+',('/out:"'+(Join-Path $stage 'RelicLedger.dll')+'"'))+$references+$sources | Set-Content -LiteralPath $response -Encoding utf8
& $dotnetExe $Compiler "@$response"
if($LASTEXITCODE -ne 0){throw 'Compilation failed.'}
if($RunTests){
  $testAssembly=Join-Path $scratch 'RelicLedger.CoreTests.dll'
  $testResponse=Join-Path $scratch 'tests.rsp'
  $testSources=Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Core') -Filter '*.cs' | ForEach-Object {'"'+$_.FullName+'"'}
  $testSources+='"'+(Join-Path $PSScriptRoot 'Tests\Program.cs')+'"'
  $testSources+='"'+(Join-Path $PSScriptRoot 'Tests\AttributionCases.cs')+'"'
  @('/nologo','/target:exe','/nullable:enable','/langversion:11','/nostdlib+',('/out:"'+$testAssembly+'"'))+$references+$testSources | Set-Content -LiteralPath $testResponse -Encoding utf8
  & $dotnetExe $Compiler "@$testResponse"
  if($LASTEXITCODE -ne 0){throw 'Test compilation failed.'}
  & $dotnetExe exec --runtimeconfig (Join-Path $gameData 'sts2.runtimeconfig.json') --depsfile (Join-Path $gameData 'sts2.deps.json') $testAssembly
  if($LASTEXITCODE -ne 0){throw 'Core tests failed.'}
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'mod_manifest.json') -Destination $stage -Force
foreach($file in @('README.md','Install.ps1','Install.cmd','LICENSE','UNINSTALL.txt')){if(Test-Path -LiteralPath (Join-Path $PSScriptRoot $file)){Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $stage -Force}}
$version=(Get-Content -LiteralPath (Join-Path $stage 'mod_manifest.json') -Raw | ConvertFrom-Json).version
$zip=Join-Path $PSScriptRoot "RelicLedger-v$version.zip"
Compress-Archive -LiteralPath $stage -DestinationPath $zip -Force
Write-Host "Built: $zip"
Write-Host "Game:  $GamePath"
