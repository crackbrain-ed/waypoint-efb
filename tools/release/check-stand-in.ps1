# Refuses a folder that must not be packed: a file in it holds the mark of the SimConnect stand-in (tests/WayPoint.SimStandIn),
# one of the two real SimConnect libraries is missing, or a file can't be read. pack.ps1 calls it before vpk.
param([Parameter(Mandatory)][string]$Folder)
$ErrorActionPreference = 'Stop'

$project = [xml](Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\..\tests\WayPoint.SimStandIn\WayPoint.SimStandIn.csproj'))
$mark = [string]($project.Project.PropertyGroup.StandInMark | Where-Object { $_ } | Select-Object -First 1)
# An empty mark would be found everywhere, a short one by chance.
if ($mark.Length -lt 20) { throw 'No usable <StandInMark> in WayPoint.SimStandIn.csproj: the files cannot be checked, so nothing is packed.' }

$Folder = (Resolve-Path -LiteralPath $Folder).ProviderPath
foreach ($name in 'Microsoft.FlightSimulator.SimConnect.dll', 'SimConnect.dll') {
    if (-not (Test-Path -LiteralPath (Join-Path $Folder $name) -PathType Leaf)) { throw "$name is missing from the folder: nothing is packed without it." }
}

# One byte is one character in Latin-1, so any bytes can be looked for as text.
$latin = [Text.Encoding]::GetEncoding(28591)
$needles = @([Text.Encoding]::UTF8, [Text.Encoding]::Unicode, [Text.Encoding]::BigEndianUnicode | ForEach-Object { $latin.GetString($_.GetBytes($mark)) })
$marked = foreach ($file in Get-ChildItem -LiteralPath $Folder -Recurse -File -Force) {
    $text = $latin.GetString([IO.File]::ReadAllBytes($file.FullName))
    if ($needles.Where({ $text.IndexOf($_, [StringComparison]::Ordinal) -ge 0 }).Count -gt 0) { $file.FullName.Substring($Folder.TrimEnd('\').Length + 1) }
}
if ($marked) { throw "These files hold the SimConnect stand-in, which is for tests only, so nothing is packed: $($marked -join ', ')" }
