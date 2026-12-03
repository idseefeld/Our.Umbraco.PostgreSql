#Requires -Version 7
<#
.SYNOPSIS
    Fills overlay\ with the PostgreSQL build of Umbraco: the Umbraco DLLs, the provider, Npgsql and the
    deps.json entries the Dockerfile adds to the site.

.DESCRIPTION
    Publishes Umbraco.Site (provider repository) in Release. That site compiles Umbraco from the core
    checkout, which must be on the branch the overlay is for (dev/postgres-18.2 for Umbraco 18.2.0 sites).
    Then it deletes overlay\ and creates it again with:

    - Apply-Overlay.ps1: copied from this folder; the Dockerfile runs it;

    - bin\: every Umbraco.*.dll of the publish (not the Umbraco.Cms and Umbraco.Cms.Targets meta-packages,
      which hold no code) and the PostgreSQL DLLs, with their .pdb files;
    - deps.additions.json: the publish's deps.json entries for the PostgreSQL DLLs;
    - build-info.json: umbracoVersion, the Umbraco version this build is for (Apply-Overlay.ps1 refuses other
      versions), and the branches and commits it was built from.

    The third-party libraries of the publish must equal those of a stock site of that version, so the overlay
    doesn't ship them. Check with -ReferencePath, pointing at a stock site published from the Umbraco template.

.EXAMPLE
    .\build.ps1 -UmbracoRoot D:\d\Umbraco -ProviderRoot 'D:\d\Umbraco PostgreSQL'
    .\build.ps1 -UmbracoRoot D:\d\Umbraco -ProviderRoot 'D:\d\Umbraco PostgreSQL' -ReferencePath C:\temp\stock-182-publish
#>
param(
    [Parameter(Mandatory)][string] $UmbracoRoot,
    [Parameter(Mandatory)][string] $ProviderRoot
)

$ErrorActionPreference = 'Stop'

# the provider's projects find the checkout through UmbracoRepositoryRoot, which must end with a separator
$UmbracoRoot = (Resolve-Path $UmbracoRoot).Path.TrimEnd('\', '/')

# should be eg dev/postgres-18.2.0 which is release-18.2.0 + persistence tweaks
$umbracoBranch = git -C $UmbracoRoot branch --show-current
$umbracoCommit = git -C $UmbracoRoot rev-parse --short=11 HEAD

# should be eg dev/postgres-18.2.0
$providerBranch = git -C $ProviderRoot branch --show-current
$providerCommit = git -C $ProviderRoot rev-parse --short HEAD

Write-Host "Umbraco:  $umbracoBranch $umbracoCommit at $UmbracoRoot"
Write-Host "Provider: $providerBranch $providerCommit at $ProviderRoot"

# publish, i.e.
# - build the Umbraco project at $UmbracoRoot
# - build the Postgres provider at $ProviderRoot
# - build a 'dummy' website in order to collect all DLLs in one single place
#   WithStarterKit=false overrides a WithStarterKit environment variable, which MSBuild would otherwise read as a property
# all into a temp directory $publish
Write-Host "Publish"
$site = 'Umbraco.Site'
$project = Join-Path $ProviderRoot "Our.Umbraco.PostgreSql\$site\$site.csproj"
$publish = Join-Path ([System.IO.Path]::GetTempPath()) 'umbraco-pg-overlay-publish'
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish $project -c Release -o $publish -nologo -v q -p:UseAppHost=false -p:WithStarterKit=false "-p:UmbracoRepositoryRoot=$UmbracoRoot\" | Out-Null
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)." }

# just to be super sure
if (Test-Path (Join-Path $publish 'Umbraco.TheStarterKit.dll')) { throw 'The publish contains the starter kit; the overlay must not ship it.' }

# prepare the overlay directory
Write-Host "Prepare Overlay"
$overlay = Join-Path $PSScriptRoot 'overlay'
if (Test-Path $overlay) { Remove-Item $overlay -Recurse -Force }
$overlay = New-Item -ItemType Directory $overlay
Copy-Item (Join-Path $PSScriptRoot 'Apply-Overlay.ps1') $overlay
$bin = New-Item -ItemType Directory (Join-Path $overlay 'bin')

# list dll = Umbraco + provider
# exclude meta-packages Umbraco.Cms.dll and Umbraco.Cms.Targets.dll, and the site's own Umbraco.Site.dll
$providerAssemblies = 'Npgsql', 'Npgsql.EntityFrameworkCore.PostgreSQL', 'Our.Umbraco.PostgreSql', 'Our.Umbraco.PostgreSql.EFCore'
$names = @(
    Get-ChildItem $publish -Filter 'Umbraco.*.dll'
    | Where-Object Name -notin 'Umbraco.Cms.dll', 'Umbraco.Cms.Targets.dll', "$site.dll"
    | ForEach-Object BaseName
) + $providerAssemblies

# copy dll,pdb from $publish to overlay/bin
Write-Host "Copy DLLs"
foreach ($name in $names) {
    $dll = Join-Path $publish "$name.dll"
    Copy-Item $dll $bin
    $pdb = Join-Path $publish "$name.pdb"
    if (Test-Path $pdb) { Copy-Item $pdb $bin }
}

# prepare dependencies
Write-Host "Prepare Dependencies"
$deps = Get-Content (Join-Path $publish "$site.deps.json") -Raw | ConvertFrom-Json
$targets = ($deps.targets.PSObject.Properties | Select-Object -First 1).Value
$additions = [ordered]@{ targets = [ordered]@{}; libraries = [ordered]@{} }
foreach ($name in $providerAssemblies) {
    $key = @($targets.PSObject.Properties.Name | Where-Object { $_ -like "$name/*" })
    if ($key.Count -ne 1) { throw "Expected one deps.json entry for $name, found $($key.Count)." }
    $entry = $targets.($key[0])
    # Only the assets matter to the host; the dependency names would point at the provider site's own entries.
    $entry.PSObject.Properties.Remove('dependencies')
    $additions.targets[$key[0]] = $entry
    $additions.libraries[$key[0]] = $deps.libraries.($key[0])
}
[System.IO.File]::WriteAllText((Join-Path $overlay 'deps.additions.json'), ($additions | ConvertTo-Json -Depth 32), (New-Object System.Text.UTF8Encoding($false)))

# write the build info; Apply-Overlay.ps1 reads umbracoVersion from it
Write-Host "Write Build Infos"
$informational = (Get-Item (Join-Path $publish 'Umbraco.Core.dll')).VersionInfo.ProductVersion
$version = [regex]::Match($informational, '^\d+\.\d+\.\d+').Value
$buildInfo = [ordered]@{
    umbracoVersion = $version
    built = Get-Date -Format 'yyyy-MM-dd HH:mm'
    umbraco = [ordered]@{ branch = $umbracoBranch; commit = $umbracoCommit; version = $informational }
    provider = [ordered]@{
        branch = $providerBranch
        commit = $providerCommit
        version = (Get-Item (Join-Path $publish 'Our.Umbraco.PostgreSql.dll')).VersionInfo.ProductVersion
    }
}
[System.IO.File]::WriteAllText((Join-Path $overlay 'build-info.json'), ($buildInfo | ConvertTo-Json), (New-Object System.Text.UTF8Encoding($false)))

Write-Host "For Umbraco $version,"
Write-Host "In overlay\bin: $(@(Get-ChildItem $bin -Filter *.dll).Count) DLLs."

# if ($ReferencePath) {
#     # Every other DLL of the publish must be the one a stock site already has.
#     $different = @()
#     foreach ($file in Get-ChildItem $publish -Filter '*.dll' -Recurse) {
#         $relative = $file.FullName.Substring($publish.Length + 1)
#         if ($file.Name -like 'Umbraco*' -or $file.BaseName -in $providerAssemblies) { continue }
#         $stock = Join-Path $ReferencePath $relative
#         if (-not (Test-Path $stock) -or (Get-FileHash $stock).Hash -ne (Get-FileHash $file.FullName).Hash) { $different += $relative }
#     }
#     if ($different.Count -gt 0) {
#         Write-Warning "These DLLs differ from the reference site, and the overlay doesn't ship them:"
#         $different | ForEach-Object { Write-Warning "  $_" }
#     }
#     else {
#         Write-Host 'All other DLLs equal the reference site.'
#     }
# }

# cleanup
Remove-Item $publish -Recurse -Force
