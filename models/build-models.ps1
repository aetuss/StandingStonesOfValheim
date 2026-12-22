# Makes the stones' models and packs them for the game:
#   1. each models\<god>.py in Blender (headless), from its concept picture in models\art: <god>.fbx, <god>_tex.png, <god>_bump.png
#   2. those into a Unity project of the mod's own; Unity (batch mode, the game's own version) builds and checks the bundle ssov_models
#   3. the bundle into models\bundle\ssov_models, which build.ps1 puts inside the dll
# Blender and Unity are needed only for this, not for build.ps1.
# -Only tyr,bragi: just these made again, the others kept as the last run made them. Pictures to look at: <god>.py -- <folder>
param(
    [string]$Blender = "C:\Blender\blender.exe",
    [string]$Unity = "C:\UnityModel\6000.0.85f2\Editor\Unity.exe",
    [string]$Project = (Join-Path $env:USERPROFILE "vhm\ssov-unity"),
    [string]$Work = (Join-Path $env:USERPROFILE "vhm\ssov-models\made"),
    [string[]]$Only = @(),
    [int]$AtOnce = 2
)
$ErrorActionPreference = "Stop"
$Only = @($Only | ForEach-Object { $_ -split "," } | Where-Object { $_ })
$root = $PSScriptRoot
$assets = Join-Path $Project "Assets\SSoV"
$editor = Join-Path $Project "Assets\Editor"
New-Item -ItemType Directory -Force $assets, $editor, $Work | Out-Null
Copy-Item (Join-Path $root "unity\SsovBuild.cs") $editor -Force
$scripts = @(Get-ChildItem $root -Filter *.py | Where-Object { -not $_.Name.StartsWith("_") })
$todo = @($scripts | Where-Object { $Only.Count -eq 0 -or $Only -contains $_.BaseName })
$making = @()
foreach ($s in $todo) {
    $n = $s.BaseName
    # (the last run's files out of the way: a script that fails mustn't leave its old model standing in)
    Remove-Item "$Work\$n.fbx", "$Work\${n}_tex.png", "$Work\${n}_bump.png" -ErrorAction SilentlyContinue
    while (@($making | Where-Object { -not $_.HasExited }).Count -ge $AtOnce) { Start-Sleep -Milliseconds 200 }
    $p = Start-Process $Blender -ArgumentList "--background --factory-startup --python `"$($s.FullName)`" -- `"$Work`" nolook" -RedirectStandardOutput "$Work\$n.log" -RedirectStandardError "$Work\$n.err" -PassThru -WindowStyle Hidden
    $null = $p.Handle
    $making += $p
}
$making | ForEach-Object { $_.WaitForExit() }
foreach ($s in $todo) {
    $n = $s.BaseName
    Get-Content "$Work\$n.log" | Select-String "^STONE" | ForEach-Object { $_.Line }
    if (-not (Select-String -Path "$Work\$n.log" -Pattern "^STONE .*; OK")) { throw "$n failed its own check: $Work\$n.log" }
    foreach ($f in "$n.fbx", "${n}_tex.png", "${n}_bump.png") { if (-not (Test-Path "$Work\$f")) { throw "Blender made no $f" }; Copy-Item "$Work\$f" $assets -Force }
}
$names = @($scripts | ForEach-Object BaseName | Where-Object { Test-Path (Join-Path $assets "$_.fbx") })
$bundle = Join-Path $Project "Bundles\ssov_models"
Remove-Item $bundle, "$bundle.manifest" -ErrorAction SilentlyContinue
$env:SSOV_MODELS = $names -join ","
$log = Join-Path $Work "unity.log"
& $Unity -batchmode -quit -projectPath $Project -executeMethod SsovBuild.Build -logFile $log | Out-Null
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $bundle)) { throw "Unity's build failed (exit $LASTEXITCODE); see $log" }
$checked = @(Select-String -Path $log -Pattern "^SSoV check" | ForEach-Object Line)
$checked
if ($checked.Count -ne $names.Count -or ($checked | Where-Object { $_ -match "BAD" })) { throw "The bundle failed its check; see $log" }
New-Item -ItemType Directory -Force (Join-Path $root "bundle") | Out-Null
Copy-Item $bundle (Join-Path $root "bundle\ssov_models") -Force
"Bundle: $([math]::Round((Get-Item $bundle).Length / 1KB)) KB, $($names.Count) stones"
