# wayPoint's release: the self-contained program, its page, the vPilot plugin, the example flight, the licence and
# THIRD-PARTY-NOTICES.md, packed by Velopack into Setup.exe, the update packages and a portable zip, in tools\release\out.
# Run from anywhere on Windows:  powershell -ExecutionPolicy Bypass -File tools\release\pack.ps1 [-Notes notes.md]
# Needs the .NET 10 SDK, Node.js, the MSFS 2024 SDK (as a normal build) and vpk: dotnet tool install -g vpk
param(
    # Markdown shown by the installer and kept with the release; optional.
    [string]$Notes
)
$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$out = Join-Path $PSScriptRoot 'out'
$publish = Join-Path $out 'publish'
$app = Join-Path $root 'src\WayPoint.App'

# The one version: Directory.Build.props.
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { throw 'No <Version> in Directory.Build.props.' }
$build = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.WayPointBuild | Where-Object { $_ } | Select-Object -First 1
if (-not $build) { throw 'No <WayPointBuild> in Directory.Build.props.' }
# The package's own number, for the updater takes only a higher one and knows no builds: patch times 100, plus the build.
# 1.0.22 build 3 is 1.0.2203. Copies already installed read at most five digits, and build 99 must stay below the next version.
if ($version -notmatch '^(\d+)\.(\d+)\.(\d{1,3})$') { throw "Version $version can't be packed: three numbers, the last one at most 999." }
$major, $minor, $patch = [int]$Matches[1], [int]$Matches[2], [int]$Matches[3]
if ($build -notmatch '^[1-9]\d?$') { throw "Build $build can't be packed: a build is 1 to 99." }
$package = "$major.$minor.$($patch * 100 + [int]$build)"
Write-Host "wayPoint $version build $build, package $package"

# What the parts wayPoint ships with ask for goes with every copy: without it nothing is packed.
$notices = Join-Path $root 'THIRD-PARTY-NOTICES.md'
if (-not (Test-Path -LiteralPath $notices -PathType Leaf)) { throw 'THIRD-PARTY-NOTICES.md is missing from the repository root: wayPoint is not packed without it.' }
if ((Get-Item -LiteralPath $notices).Length -eq 0) { throw 'THIRD-PARTY-NOTICES.md is empty: wayPoint is not packed without it.' }

if (-not (Get-Command vpk -ErrorAction SilentlyContinue)) { throw 'vpk was not found. Install it with: dotnet tool install -g vpk' }

if (Test-Path (Join-Path $out "wayPointEFB-$package-full.nupkg")) {
    throw "wayPoint $version build $build is package $package, and $package is already packed in $out. Raise the build or the version, or delete the folder to pack it again."
}
# A fresh output folder; the packages of earlier versions are kept for the delta packages.
if (Test-Path $publish) { Remove-Item -Recurse -Force $publish }
New-Item -ItemType Directory -Force $publish | Out-Null

# The program, self-contained: no .NET install needed on the pilot's PC.
& dotnet publish $app -c Release -r win-x64 --self-contained -o $publish -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)." }

# The build puts the page, the plugin and the tablet's app beside the exe in its own output folder only; publish leaves them out.
$built = Join-Path $app 'bin\Release\net10.0-windows\win-x64'
$page = Join-Path $built 'wwwroot'
if (-not (Test-Path (Join-Path $page 'index.html'))) { throw "The built page is missing: $page" }
if (Test-Path (Join-Path $publish 'wwwroot')) { Remove-Item -Recurse -Force (Join-Path $publish 'wwwroot') }
Copy-Item -Recurse $page (Join-Path $publish 'wwwroot')
# The helper goes with the program that carries its digest: another file would never be started.
$helper = Join-Path $publish 'WayPoint.CloseHelper.exe'
if (-not (Test-Path -LiteralPath $helper -PathType Leaf)) { throw "The helper that closes apps is missing: $helper" }
$digest = (Get-FileHash -LiteralPath $helper -Algorithm SHA256).Hash.ToLowerInvariant()
if (-not [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes((Join-Path $publish 'WayPoint.App.dll'))).Contains($digest)) { throw 'WayPoint.App.dll was built with another WayPoint.CloseHelper.exe.' }
$plugin = Join-Path $built 'vpilot-plugin\WayPoint.VPilotPlugin.dll'
if (Test-Path $plugin) {
    New-Item -ItemType Directory -Force (Join-Path $publish 'vpilot-plugin') | Out-Null
    Copy-Item $plugin (Join-Path $publish 'vpilot-plugin')
} else {
    Write-Warning 'This build holds no vPilot plugin (vPilot was not found at build time); the release goes without it.'
}
$tablet = Join-Path $built 'tablet-package'
foreach ($name in 'waypoint-efb-tablet', 'waypoint-toolbar') {
    if (-not (Test-Path (Join-Path $tablet "$name\manifest.json"))) { throw "The package for MSFS is missing: $(Join-Path $tablet $name)" }
}
if (Test-Path (Join-Path $publish 'tablet-package')) { Remove-Item -Recurse -Force (Join-Path $publish 'tablet-package') }
Copy-Item -Recurse $tablet (Join-Path $publish 'tablet-package')
$fixtures = Join-Path $publish 'tests\fixtures'
New-Item -ItemType Directory -Force $fixtures | Out-Null
Copy-Item (Join-Path $root 'tests\fixtures\example-flight.jsonl') $fixtures
Copy-Item (Join-Path $root 'LICENSE') $publish
Copy-Item -LiteralPath $notices $publish

# No file may name the person who built it: the profile folder and the Windows name, as plain text and as UTF-16, however
# the slashes are written. Taken from this PC's environment, so neither stands here.
$needles = @()
foreach ($name in @($env:USERPROFILE, $env:USERNAME)) {
    if ($name) { $needles += @($name, $name.Replace('\', '/'), $name.Replace('\', '\\')) }
}
$needles = @($needles | Select-Object -Unique)
if ($needles.Count -eq 0) { throw 'This PC gives neither USERPROFILE nor USERNAME: the files cannot be checked, so nothing is packed.' }
$latin = [Text.Encoding]::GetEncoding(28591)
$found = foreach ($file in Get-ChildItem -LiteralPath $publish -Recurse -File) {
    # One byte is one character here, so a UTF-16 name is the same letters with a zero after each.
    $text = $latin.GetString([IO.File]::ReadAllBytes($file.FullName))
    foreach ($needle in $needles) {
        if (@([Text.Encoding]::UTF8, [Text.Encoding]::Unicode, $latin).Where({ $text.IndexOf($latin.GetString($_.GetBytes($needle)), [StringComparison]::OrdinalIgnoreCase) -ge 0 }).Count -gt 0) {
            $file.FullName.Substring($publish.Length + 1)
            break
        }
    }
}
if ($found) { throw "These files name this PC's user, so nothing is packed: $($found -join ', ')" }

# The stand-in for SimConnect is for tests only: a folder that holds it, or lacks the real libraries, is not packed.
& (Join-Path $PSScriptRoot 'check-stand-in.ps1') -Folder $publish

# Velopack: Setup.exe, the full (and, with an earlier version in out, delta) package, RELEASES, releases.win.json and
# the portable zip. The shortcuts carry wayPoint's own app id, so notifications keep the name and the diamond.
$pack = @(
    'pack', '--packId', 'wayPointEFB', '--packVersion', $package, '--packTitle', 'wayPoint EFB',
    '--runtime', 'win-x64', '--packDir', $publish, '--mainExe', 'WayPoint.App.exe', '--icon', (Join-Path $app 'wayPoint.ico'),
    '--aumid', 'wayPoint.EFB', '--outputDir', $out
)
if ($Notes) { $pack += @('--releaseNotes', (Resolve-Path $Notes).Path) }
& vpk @pack
if ($LASTEXITCODE -ne 0) { throw "vpk pack failed ($LASTEXITCODE)." }

# Checksums for the two files a pilot downloads.
foreach ($name in 'wayPointEFB-win-Setup.exe', 'wayPointEFB-win-Portable.zip') {
    $file = Join-Path $out $name
    if (-not (Test-Path $file)) { throw "vpk did not write $name." }
    "$((Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant())  $name" | Set-Content -Encoding ascii "$file.sha256"
}

# What every wayPoint reads to know the latest one. Upload it to the release together with Setup.exe, or after it.
# Plain ASCII: wayPoint refuses a file it doesn't understand, and a byte order mark is one.
# Builds 1 and 2 of 1.0.22 update by themselves only to another version, so for 1.0.22 it holds the package's number.
$latest = if ($version -eq '1.0.22') { "{`"version`":`"$package`"}" } else { "{`"version`":`"$version`",`"build`":$build}" }
$latest | Set-Content -Encoding ascii -NoNewline (Join-Path $out 'latest.json')

Get-ChildItem $out -File | Sort-Object Name | Format-Table Name, @{ n = 'MB'; e = { '{0:N1}' -f ($_.Length / 1MB) } } -AutoSize
