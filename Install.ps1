param([string]$GamePath)
$ErrorActionPreference='Stop'
if(-not $GamePath){
  $steam=Get-ItemPropertyValue 'HKCU:\Software\Valve\Steam' -Name SteamPath -ErrorAction SilentlyContinue
  $roots=@($steam,'C:\Program Files (x86)\Steam') | Where-Object { $_ }
  $vdfPath=if($steam){Join-Path $steam 'steamapps\libraryfolders.vdf'}
  if($vdfPath -and (Test-Path -LiteralPath $vdfPath)){
    $roots+=[regex]::Matches((Get-Content -LiteralPath $vdfPath -Raw),'"path"\s+"([^"]+)"') | ForEach-Object {$_.Groups[1].Value.Replace('\\','\')}
  }
  $GamePath=$roots | ForEach-Object {Join-Path $_ 'steamapps\common\Slay the Spire 2'} | Where-Object {Test-Path -LiteralPath (Join-Path $_ 'SlayTheSpire2.exe')} | Select-Object -First 1
}
if(-not $GamePath -or -not (Test-Path -LiteralPath (Join-Path $GamePath 'data_sts2_windows_x86_64\sts2.dll'))){throw 'Pass -GamePath with your Slay the Spire 2 install folder.'}
if(Get-Process -Name SlayTheSpire2 -ErrorAction SilentlyContinue){throw 'Close Slay the Spire 2, then run this installer again.'}
$source=if(Test-Path -LiteralPath (Join-Path $PSScriptRoot 'RelicLedger.dll')){$PSScriptRoot}else{Join-Path $PSScriptRoot 'dist\RelicLedger'}
if(-not (Test-Path -LiteralPath (Join-Path $source 'RelicLedger.dll'))){throw 'Build the mod first with Build.ps1, or extract the release ZIP.'}
$target=Join-Path $GamePath 'mods\RelicLedger'
New-Item -ItemType Directory -Path $target -Force | Out-Null
foreach($file in @('RelicLedger.dll','mod_manifest.json')){Copy-Item -LiteralPath (Join-Path $source $file) -Destination $target -Force}
Write-Host "Installed Relic Ledger in $target"
Write-Host 'Enable Relic Ledger in Modding and restart if prompted. Hover over a relic for highlights, click for details, or press F8.'
