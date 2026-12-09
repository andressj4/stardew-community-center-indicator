# Genera el ZIP para Nexus Mods en la carpeta nexus.
# Uso: .\empaquetar.ps1 -Autor TuUsuario -NexusId 12345
param(
    [Parameter(Mandatory)] [ValidatePattern('^[^"\\]+$')] [string] $Autor,
    [Parameter(Mandatory)] [ValidateRange(1, 99999999)] [int] $NexusId
)
$ErrorActionPreference = 'Stop'
$manifestPath = Join-Path $PSScriptRoot 'manifest.json'

$manifest = [IO.File]::ReadAllText($manifestPath)
$manifest = $manifest -replace '"Author": "[^"]*"', ('"Author": "' + $Autor.Replace('$', '$$') + '"')
$manifest = $manifest -replace '"UpdateKeys": \[[^\]]*\]', ('"UpdateKeys": [ "Nexus:' + $NexusId + '" ]')
$version = ($manifest | ConvertFrom-Json).Version
[IO.File]::WriteAllText($manifestPath, $manifest)

dotnet build (Join-Path $PSScriptRoot 'BundleIndicator.csproj') -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'La compilacion fallo.' }

$temp = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid())
$folder = Join-Path $temp 'CommunityCenterIndicator'
New-Item -ItemType Directory $folder | Out-Null
try {
    Copy-Item $manifestPath, (Join-Path $PSScriptRoot 'bin\Release\net6.0\BundleIndicator.dll') $folder
    Copy-Item (Join-Path $PSScriptRoot 'i18n') $folder -Recurse
    $zip = Join-Path $PSScriptRoot "nexus\CommunityCenterIndicator $version.zip"
    # Rutas con barras normales: Windows PowerShell 5.1 las guarda con barras invertidas.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if (Test-Path $zip) { Remove-Item $zip -Force }
    Add-Type -AssemblyName System.IO.Compression
    $archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
    try {
        foreach ($file in Get-ChildItem $folder -Recurse -File) {
            $name = $file.FullName.Substring($temp.Length + 1).Replace([IO.Path]::DirectorySeparatorChar, '/')
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $name) | Out-Null
        }
    }
    finally {
        $archive.Dispose()
    }
}
finally {
    Remove-Item $temp -Recurse -Force
}
Write-Host "Listo: $zip"
