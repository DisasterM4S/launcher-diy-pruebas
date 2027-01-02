# Monta el zip de una versión ya compilada con Publicar.ps1: el programa y el randomizador de la carpeta publicada, la
# guía de docs y los emuladores del zip anterior. Azahar es el que dice CREDITOS.md: para cambiarlo, pon allí la versión
# y deja su zip oficial (azahar-windows-msvc-<versión>.zip) en la carpeta «emuladores» de las herramientas.
# Antes de darlo por bueno comprueba que la versión es la que se pide, que el randomizador es el del código, y que no
# lleva juegos, partidas ni datos de este PC.
# Uso: .\scripts\Empaquetar.ps1 -Version 0.3.51
#      .\scripts\Empaquetar.ps1 -Version 0.3.51 -Privado 'mi-correo','mi-alias'   (textos que tampoco pueden aparecer dentro)
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Version,
    [string]$Carpeta = 'artifacts\Publicacion\Launcher DIY',
    # Zip del que salen los emuladores. Sin indicarlo, el de la versión más alta que haya en artifacts.
    [string]$Anterior,
    [string]$Salida,
    [string[]]$Privado = @()
)

$ErrorActionPreference = 'Stop'
# La raíz del proyecto.
$repo = Split-Path -Parent $PSScriptRoot
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

function Get-FullPath([string]$Path) { if ([IO.Path]::IsPathRooted($Path)) { $Path } else { Join-Path $repo $Path } }

$root = 'Launcher DIY/'
$guideName = 'LEEME - Launcher DIY.txt'
$source = Get-FullPath $Carpeta
$artifacts = Join-Path $repo 'artifacts'
$target = if ($Salida) { Get-FullPath $Salida } else { Join-Path $artifacts "Launcher DIY $Version - Pokemon Nuzlocke.zip" }
$guide = Get-Content -LiteralPath (Join-Path $repo "docs\$guideName") -Raw -Encoding UTF8

if (-not $Anterior) {
    $Anterior = Get-ChildItem -LiteralPath $artifacts -Filter 'Launcher DIY * - *.zip' -File | Where-Object { $_.FullName -ne $target } |
        Sort-Object { [Version][regex]::Match($_.Name, '\d+\.\d+\.\d+').Value } | Select-Object -Last 1 -ExpandProperty FullName
}
if (-not $Anterior) { throw 'No hay un zip anterior del que sacar los emuladores. Indícalo con -Anterior.' }
$Anterior = Get-FullPath $Anterior

$executable = Join-Path $source 'Launcher DIY.exe'
$built = (Get-Item -LiteralPath $executable).VersionInfo.ProductVersion -replace '\+.*$'
if ($built -ne $Version) { throw "La carpeta publicada es la $built, no la $Version. Cambia <Version> y ejecuta Publicar.ps1." }

# El randomizador publicado tiene que ser el del código: ni falta una pieza ni sobra una de antes.
$java = @(Get-ChildItem -LiteralPath (Join-Path $repo 'src\LauncherDIY.App\RandomizadorPokemon') -Filter 'DiyPokemon*.java' | ForEach-Object BaseName)
$classes = @(Get-ChildItem -LiteralPath (Join-Path $source 'RandomizadorPokemon') -Filter 'DiyPokemon*.class' | ForEach-Object { $_.BaseName -replace '\$.*$' } | Sort-Object -Unique)
$difference = @(Compare-Object $java $classes)
if ($difference) { throw "El randomizador publicado no es el del código: $(($difference | ForEach-Object InputObject) -join ', ')." }
$java = @(Get-ChildItem -LiteralPath (Join-Path $repo 'src\LauncherDIY.App\RandomizadorPokemon\Boundless') -Include '*.java', '*.ini' -File -Recurse | ForEach-Object BaseName | Sort-Object)
$classes = @(Get-ChildItem -LiteralPath (Join-Path $source 'RandomizadorPokemon\Boundless') -Include '*.class', '*.ini' -File -Recurse | ForEach-Object { $_.BaseName -replace '\$.*$' } | Sort-Object -Unique)
$difference = @(Compare-Object $java $classes)
if ($difference) { throw "Las clases de Boundless Black 2 publicadas no son las del código: $(($difference | ForEach-Object InputObject) -join ', ')." }

$games = '.cxi', '.3ds', '.cci', '.cia', '.nds', '.dsi', '.gba', '.gbc', '.gb', '.sav', '.xci', '.nsp', '.nup', '.wua', '.wux', '.rvz', '.wbfs', '.iso'
$latin = [Text.Encoding]::GetEncoding(28591)
$secrets = @($env:USERNAME, $env:COMPUTERNAME) + $Privado | Where-Object { $_ } | ForEach-Object { $_; $latin.GetString([Text.Encoding]::Unicode.GetBytes($_)) }
function Test-Clean([string]$Name, [byte[]]$Bytes) {
    if ($games -contains [IO.Path]::GetExtension($Name).ToLowerInvariant()) { throw "No se puede repartir un juego ni una partida: $Name" }
    # Thealexbarney es el autor de LibHac, no alguien de este PC.
    $text = $latin.GetString($Bytes).Replace('Thealexbarney', '')
    foreach ($secret in $secrets) {
        if ($text.IndexOf($secret, [StringComparison]::Ordinal) -ge 0) { throw "Hay datos de este PC dentro de $Name." }
    }
}

$azahar = [regex]::Match((Get-Content -LiteralPath (Join-Path $repo 'CREDITOS.md') -Raw -Encoding UTF8), 'Azahar (\d+(?:\.\d+)+), sin cambios').Groups[1].Value
if (-not $azahar) { throw 'CREDITOS.md no dice qué Azahar va dentro.' }
$azaharFolder = "Emuladores/Azahar/azahar-windows-msvc-$azahar/"

$pending = "$target.tmp"
if (Test-Path -LiteralPath $pending) { [IO.File]::Delete($pending) }
$count = 0
try {
    $zip = [IO.Compression.ZipFile]::Open($pending, 'Create')
    $before = [IO.Compression.ZipFile]::OpenRead($Anterior)
    try {
        function Add-Bytes([string]$Name, [byte[]]$Bytes, [DateTimeOffset]$Date) {
            Test-Clean $Name $Bytes
            $entry = $zip.CreateEntry($root + $Name, 'Optimal')
            $entry.LastWriteTime = $Date
            $stream = $entry.Open()
            try { $stream.Write($Bytes, 0, $Bytes.Length) } finally { $stream.Dispose() }
            $script:count++
        }

        # Lo propio lleva la fecha de hoy: el instalador de hasta la 0.3.47 se salta lo que tenga el mismo tamaño y fecha.
        $now = [DateTimeOffset]::Now
        foreach ($file in Get-ChildItem -LiteralPath $source -Recurse -File) {
            $name = $file.FullName.Substring($source.Length + 1).Replace('\', '/')
            $date = if ($name.StartsWith('RandomizadorPokemon/Java/')) { [DateTimeOffset]$file.LastWriteTime } else { $now }
            Add-Bytes $name ([IO.File]::ReadAllBytes($file.FullName)) $date
        }
        $text = $guide.Replace('{version}', $Version) -replace "`r?`n", "`r`n"
        $utf8 = New-Object Text.UTF8Encoding $true
        Add-Bytes $guideName ($utf8.GetPreamble() + $utf8.GetBytes($text)) $now

        # Las licencias de lo que va dentro. El código que pide la GPL está en la página del proyecto (Publicar-Codigo.ps1).
        Add-Bytes 'Licencias/CREDITOS.txt' ([IO.File]::ReadAllBytes((Join-Path $repo 'CREDITOS.md'))) $now
        foreach ($file in Get-ChildItem -LiteralPath (Join-Path $repo 'docs\licencias') -File) {
            Add-Bytes "Licencias/$($file.Name)" ([IO.File]::ReadAllBytes($file.FullName)) $now
        }

        $emulators = @($before.Entries | Where-Object { $_.FullName -like "$($root)Emuladores/*" -and -not $_.FullName.EndsWith('/') })
        if (-not $emulators) { throw "No hay emuladores en $Anterior." }
        if (-not ($emulators | Where-Object { $_.FullName -eq "$root$($azaharFolder)azahar.exe" })) {
            $official = Join-Path $env:LOCALAPPDATA "LauncherDIY-herramientas\emuladores\azahar-windows-msvc-$azahar.zip"
            if (-not (Test-Path -LiteralPath $official)) { throw "Falta el zip oficial de Azahar: $official" }
            $emulators = @($emulators | Where-Object { $_.FullName -notlike "$($root)Emuladores/Azahar/*" })
            $new = [IO.Compression.ZipFile]::OpenRead($official)
            $emulators += @($new.Entries | Where-Object { $_.FullName -notmatch '[\\/]$' })
        }
        foreach ($entry in $emulators) {
            $memory = New-Object IO.MemoryStream
            $stream = $entry.Open()
            try { $stream.CopyTo($memory) } finally { $stream.Dispose() }
            # El zip oficial de Azahar separa las carpetas con barras de Windows.
            $name = $entry.FullName.Replace('\', '/')
            $name = if ($name.StartsWith($root)) { $name.Substring($root.Length) } else { "Emuladores/Azahar/$name" }
            Add-Bytes $name $memory.ToArray() $entry.LastWriteTime
        }
    } finally { $before.Dispose(); if ($new) { $new.Dispose() }; $zip.Dispose() }
    if (Test-Path -LiteralPath $target) { [IO.File]::Delete($target) }
    [IO.File]::Move($pending, $target)
} finally {
    if (Test-Path -LiteralPath $pending) { [IO.File]::Delete($pending) }
}
"$target · $count archivos, $([Math]::Round((Get-Item -LiteralPath $target).Length / 1MB, 1)) MB"
