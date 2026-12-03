<#
.SYNOPSIS
    Computes the files that turn a published Umbraco site into one that runs on PostgreSQL.

.DESCRIPTION
    Runs in the Dockerfile's apply stage, on a copy of the site. It writes to -OutPath only what changes, laid
    out like the site folder, so the final stage can copy it over the site. Without -OutPath it updates the
    site folder in place, for example right after dotnet publish in a site's own Dockerfile; running it again
    changes nothing. It writes:

    - the DLLs of bin\ that the site has and that differ (Umbraco.*), with their .pdb files;
    - the DLLs of bin\ that deps.additions.json lists (Npgsql, the provider), which the site doesn't have;
    - <site>.deps.json with the entries of deps.additions.json added. .NET loads only the assemblies that
      file lists.

    It leaves out the DLLs of bin\ the site doesn't have, for example Umbraco.Cms.DevelopmentMode.Backoffice.dll
    when the site doesn't reference that package: Umbraco scans the site folder at start, and stops on an
    assembly it can't load.

    It fails if the site's Umbraco version isn't umbracoVersion in build-info.json, because it would replace the
    site's Umbraco DLLs with those of another version.
#>
param(
    [Parameter(Mandatory)][string] $SitePath,
    [Parameter(Mandatory)][string] $OverlayPath,
    [string] $OutPath
)

$ErrorActionPreference = 'Stop'

if (-not $OutPath) { $OutPath = $SitePath }

$depsFiles = @(Get-ChildItem -Path $SitePath -Filter '*.deps.json' -File)
if ($depsFiles.Count -ne 1) {
    throw "Expected exactly one *.deps.json in '$SitePath', found $($depsFiles.Count). Set SITE_DIR to the folder that holds <site>.dll."
}
$depsFile = $depsFiles[0]
$deps = Get-Content $depsFile.FullName -Raw | ConvertFrom-Json
$targets = ($deps.targets.PSObject.Properties | Select-Object -First 1).Value

$expected = (Get-Content (Join-Path $OverlayPath 'build-info.json') -Raw | ConvertFrom-Json).umbracoVersion
$core = @($targets.PSObject.Properties.Name | Where-Object { $_ -like 'Umbraco.Cms.Core/*' })
if ($core.Count -ne 1) { throw "$($depsFile.Name) doesn't list Umbraco.Cms.Core: this doesn't look like an Umbraco site." }
$actual = $core[0].Split('/')[1]
if ($actual -ne $expected) {
    throw "The site runs Umbraco $actual; this overlay is built for Umbraco $expected and would replace the site's Umbraco DLLs with that version."
}
Write-Host "Site: $($depsFile.Name), Umbraco $actual."

$additions = Get-Content (Join-Path $OverlayPath 'deps.additions.json') -Raw | ConvertFrom-Json
$newAssemblies = @{}
foreach ($entry in $additions.targets.PSObject.Properties) {
    $name = $entry.Name.Split('/')[0]
    $existing = @($targets.PSObject.Properties.Name | Where-Object { $_.Split('/')[0] -eq $name })
    if ($existing.Count -gt 0 -and $existing[0] -ne $entry.Name) {
        throw "The site already references $($existing[0]); the provider needs $($entry.Name)."
    }
    foreach ($asset in $entry.Value.runtime.PSObject.Properties.Name) { $newAssemblies[(Split-Path $asset -Leaf)] = $true }
}

New-Item -ItemType Directory -Force $OutPath | Out-Null
$replaced = @(); $added = @(); $skipped = @()
foreach ($file in Get-ChildItem (Join-Path $OverlayPath 'bin') -File) {
    $dll = [System.IO.Path]::ChangeExtension($file.Name, '.dll')
    $target = Join-Path $SitePath $file.Name
    if (Test-Path (Join-Path $SitePath $dll)) {
        if ((Test-Path $target) -and (Get-FileHash $target).Hash -eq (Get-FileHash $file.FullName).Hash) { continue }
        Copy-Item $file.FullName $OutPath
        if ($file.Extension -eq '.dll') { $replaced += $file.Name }
    }
    elseif ($newAssemblies.ContainsKey($dll)) {
        Copy-Item $file.FullName $OutPath
        if ($file.Extension -eq '.dll') { $added += $file.Name }
    }
    elseif ($file.Extension -eq '.dll') {
        $skipped += $file.Name
    }
}

$registered = 0
foreach ($entry in $additions.targets.PSObject.Properties) {
    if ($targets.PSObject.Properties.Name -contains $entry.Name) { continue }
    $targets | Add-Member -NotePropertyName $entry.Name -NotePropertyValue $entry.Value
    if ($deps.libraries.PSObject.Properties.Name -notcontains $entry.Name) {
        $deps.libraries | Add-Member -NotePropertyName $entry.Name -NotePropertyValue $additions.libraries.($entry.Name)
    }
    $registered++
}
[System.IO.File]::WriteAllText((Join-Path $OutPath $depsFile.Name), ($deps | ConvertTo-Json -Depth 32), (New-Object System.Text.UTF8Encoding($false)))

Write-Host "Replaced $($replaced.Count) DLLs: $($replaced -join ', ')"
Write-Host "Added $($added.Count) DLLs: $($added -join ', ')"
if ($skipped.Count -gt 0) { Write-Host "Left out $($skipped.Count) DLLs the site doesn't use: $($skipped -join ', ')" }
Write-Host "Registered $registered libraries in $($depsFile.Name)."
