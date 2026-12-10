<#
.SYNOPSIS
  Builds the Angular app and the API into one deployable site (API + Angular in wwwroot).

.EXAMPLE
  ./scripts/publish-site.ps1 -FrontendPath ..\FamilyFE
  Produces ./publish/site (upload its contents) and ./publish/familytree-site.zip.
#>
param(
    [Parameter(Mandatory)] [string] $FrontendPath,
    [string] $Output
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
if (-not $Output) { $Output = Join-Path $root 'publish' }
$frontend = Resolve-Path $FrontendPath
$site = Join-Path $Output 'site'
$zip = Join-Path $Output 'familytree-site.zip'

Write-Host '== Building Angular (production)'
Push-Location $frontend
try {
    if (-not (Test-Path node_modules)) { npm ci; if ($LASTEXITCODE) { throw 'npm ci failed' } }
    npx ng build --configuration production
    if ($LASTEXITCODE) { throw 'ng build failed' }
} finally { Pop-Location }

Write-Host '== Publishing API (Release)'
if (Test-Path $Output) { Remove-Item $Output -Recurse -Force }
dotnet publish (Join-Path $root 'src/FamilyTree.Api/FamilyTree.Api.csproj') -c Release -o $site
if ($LASTEXITCODE) { throw 'dotnet publish failed' }

Write-Host '== Copying Angular into wwwroot'
$browser = Get-ChildItem (Join-Path $frontend 'dist') -Directory | ForEach-Object { Join-Path $_.FullName 'browser' } |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $browser) { throw 'Angular build output (dist/*/browser) not found' }
$wwwroot = Join-Path $site 'wwwroot'
New-Item -ItemType Directory -Force $wwwroot | Out-Null
Copy-Item (Join-Path $browser '*') $wwwroot -Recurse -Force

Compress-Archive -Path (Join-Path $site '*') -DestinationPath $zip -Force
Write-Host "== Done: $site"
Write-Host "   Zip:  $zip"
