# Builds ModOptions.dll against a Unity 6 or Unity 7 UCU install and writes dist\ModOptions-<version>.zip.
#   .\build.ps1 -BattleTechDir <UCU install with ModTek in Mods\ModTek>
#   .\build.ps1 -BattleTechManaged <...\Managed> -ModTekLib <...\Mods\ModTek\lib>
param([string]$BattleTechDir, [string]$BattleTechManaged, [string]$ModTekLib)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$root = $PSScriptRoot
$props = @()
foreach ($name in 'BattleTechDir', 'BattleTechManaged', 'ModTekLib') {
    $value = Get-Variable $name -ValueOnly
    if ($value) { $props += "-p:$name=$((Resolve-Path -LiteralPath $value).Path)" }
}
$dist = Join-Path $root 'dist'
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
$out = Join-Path $dist 'build\ModOptions'
dotnet build (Join-Path $root 'src\ModOptions\ModOptions.csproj') -c Release -o $out --no-incremental -nologo @props
if ($LASTEXITCODE) { throw 'ModOptions did not build.' }

$folder = New-Item -ItemType Directory -Force (Join-Path $dist 'ModOptions')
Copy-Item (Join-Path $out 'ModOptions.dll'), (Join-Path $root 'ModOptions\mod.json'), (Join-Path $root 'ModOptions\README.md'), (Join-Path $root 'LICENSE') $folder.FullName
Remove-Item (Join-Path $dist 'build') -Recurse -Force
$profiles = Join-Path $root 'profiles'
if (Test-Path $profiles) { Copy-Item $profiles $folder.FullName -Recurse }
$localization = Join-Path $root 'ModOptions\localization'
if (Test-Path $localization) { Copy-Item $localization $folder.FullName -Recurse }

$version = (Get-Content (Join-Path $root 'ModOptions\mod.json') -Raw | ConvertFrom-Json).Version
$zip = Join-Path $dist "ModOptions-$version.zip"
$archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    foreach ($file in Get-ChildItem $folder.FullName -Recurse -File | Sort-Object FullName) {
        $entry = 'ModOptions/' + $file.FullName.Substring($folder.FullName.Length + 1).Replace('\', '/')
        $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entry)
    }
} finally { $archive.Dispose() }
'{0}  {1}' -f (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower(), (Split-Path $zip -Leaf)
