# Genera en "dist" el zip del plugin y agrega la versión a manifest.json, que Jellyfin lee como repositorio de plugins.
# BaseUrl es la dirección web donde se publicará el zip; sin ella, la versión correspondiente en GitHub.
param([string]$BaseUrl)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'Jellyfin.Plugin.NostalgiaTV'
$dist = Join-Path $PSScriptRoot 'dist'

dotnet build $project -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'No se pudo compilar.' }

[xml]$settings = Get-Content (Join-Path $project 'Jellyfin.Plugin.NostalgiaTV.csproj')
$version = $settings.Project.PropertyGroup.Version
$targetAbi = $settings.Project.PropertyGroup.JellyfinVersion + '.0'
$timestamp = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
$changelog = 'Control de TV en la web: cambiar de canal con nieve y numero, volver al anterior, ver desde el inicio y apagar al terminar. Logo del canal en la esquina y A continuacion entre programas, tambien en Android TV. Detecta mas episodios dobles. Menos uso de CPU y guia mas rapida.'
if (-not $BaseUrl) { $BaseUrl = "https://github.com/efernandobl1/JellyfinPluginNostalgiaTV/releases/download/v$version" }
$plugin = [ordered]@{
    guid = '7c1f0f0e-6c0b-4d0a-9a5e-2b7f4e3d9c15'
    name = 'NostalgiaTV'
    description = 'Convierte tus series, especiales y peliculas en canales con guia dentro de TV en vivo.'
    overview = 'Canales de television retro con tu biblioteca.'
    owner = 'efernandobl1'
    category = 'LiveTV'
}

# Sin BOM: Jellyfin en Linux debe leerlos igual que en Windows.
function Write-Json($path, $value) {
    [IO.File]::WriteAllText($path, (ConvertTo-Json -InputObject $value -Depth 5))
}

New-Item -ItemType Directory -Force $dist | Out-Null
$work = Join-Path $dist 'work'
New-Item -ItemType Directory -Force $work | Out-Null
Copy-Item (Join-Path $project 'bin\Release\net9.0\Jellyfin.Plugin.NostalgiaTV.dll') $work
Write-Json (Join-Path $work 'meta.json') ($plugin + [ordered]@{
    version = $version; targetAbi = $targetAbi; timestamp = $timestamp; changelog = $changelog; status = 'Active'; autoUpdate = $true
})

$zip = Join-Path $dist "nostalgiatv_$version.zip"
Compress-Archive -Path (Join-Path $work '*') -DestinationPath $zip -Force
Remove-Item $work -Recurse

$release = [ordered]@{
    version = $version
    changelog = $changelog
    targetAbi = $targetAbi
    sourceUrl = $BaseUrl.TrimEnd('/') + '/' + (Split-Path $zip -Leaf)
    checksum = (Get-FileHash $zip -Algorithm MD5).Hash.ToLowerInvariant()
    timestamp = $timestamp
}
$manifest = Join-Path $PSScriptRoot 'manifest.json'
$versions = @($release)
if (Test-Path $manifest) {
    $published = Get-Content $manifest -Raw -Encoding UTF8 | ConvertFrom-Json
    $versions += @($published[0].versions | Where-Object { $_.version -ne $version })
}
Write-Json $manifest @($plugin + [ordered]@{ versions = $versions })
Write-Output "Listo: $zip"
