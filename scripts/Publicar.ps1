[CmdletBinding()]
param(
    [string]$Dotnet = 'dotnet',
    [switch]$NoRestore,
    [string]$PokemonZxJar,
    [string]$JavaJdk,
    # Carpeta de salida. La copia del usuario (artifacts\Emulador DIY, con el nombre que tenía la aplicación hasta la
    # 0.3.43) no se toca: se actualiza con el botón «Actualizar» de la aplicación.
    [string]$Salida = 'artifacts\Publicacion\Launcher DIY'
)

$ErrorActionPreference = 'Stop'
# La raíz del proyecto.
$repo = Split-Path -Parent $PSScriptRoot

$appProject = Join-Path $repo 'src\LauncherDIY.App\LauncherDIY.App.csproj'
$buildFolder = Join-Path (Split-Path -Parent $appProject) 'bin\publicar'
$outputFolder = if ([IO.Path]::IsPathRooted($Salida)) { $Salida } else { Join-Path $repo $Salida }
$executable = Join-Path $outputFolder 'Launcher DIY.exe'

if ([bool]$PokemonZxJar -ne [bool]$JavaJdk) {
    throw 'Indica PokemonZxJar y JavaJdk juntos para preparar el randomizador.'
}
if ($PokemonZxJar) {
    $jar = (Get-Item -LiteralPath $PokemonZxJar).FullName
    $javac = Join-Path $JavaJdk 'bin\javac.exe'
    $runtime = Join-Path $JavaJdk 'jre'
    if (-not (Test-Path -LiteralPath $javac -PathType Leaf) -or
        -not (Test-Path -LiteralPath (Join-Path $runtime 'bin\java.exe') -PathType Leaf)) {
        throw 'Selecciona la carpeta de un JDK 8 de 64 bits que incluya el runtime Java.'
    }

    $bridgeFolder = Join-Path (Split-Path -Parent $appProject) 'RandomizadorPokemon'
    $bridge = @(Get-ChildItem -LiteralPath $bridgeFolder -Filter 'DiyPokemon*.java' -File | ForEach-Object FullName)
    $bridgeBuild = Join-Path (Split-Path -Parent $buildFolder) 'randomizador-pokemon'
    [IO.Directory]::CreateDirectory($bridgeBuild) | Out-Null
    # Las clases de un archivo que ya no existe no se quedan de una compilación a otra.
    Get-ChildItem -LiteralPath $bridgeBuild -Filter 'DiyPokemon*.class' -File | Remove-Item -Force
    & $javac -encoding UTF-8 -cp $jar -d $bridgeBuild $bridge
    if ($LASTEXITCODE -ne 0) {
        throw "El adaptador del randomizador terminó con código $LASTEXITCODE."
    }

    # Las clases de ZX cambiadas para Pokémon Boundless Black 2 van en su carpeta: solo se cargan con ese juego.
    $boundlessFolder = Join-Path $bridgeFolder 'Boundless'
    $boundless = @(Get-ChildItem -LiteralPath $boundlessFolder -Filter '*.java' -File -Recurse | ForEach-Object FullName)
    $boundlessBuild = Join-Path (Split-Path -Parent $buildFolder) 'randomizador-boundless'
    if (Test-Path -LiteralPath $boundlessBuild) { Remove-Item -LiteralPath $boundlessBuild -Recurse -Force }
    [IO.Directory]::CreateDirectory($boundlessBuild) | Out-Null
    & $javac -nowarn -encoding UTF-8 -cp $jar -d $boundlessBuild $boundless
    if ($LASTEXITCODE -ne 0) {
        throw "Las clases de Boundless Black 2 terminaron con código $LASTEXITCODE."
    }
    Copy-Item -LiteralPath (Join-Path $boundlessFolder 'com\dabomstew\pkrandom\config') -Destination (Join-Path $boundlessBuild 'com\dabomstew\pkrandom') -Recurse -Force
}

$buildArguments = @(
    'publish', $appProject, '-c', 'Release', '-r', 'win-x64', '--self-contained',
    '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:DebugType=None', '-o', $buildFolder
)
if ($NoRestore) {
    $buildArguments += '--no-restore'
}

& $Dotnet @buildArguments
if ($LASTEXITCODE -ne 0) {
    throw "La compilación terminó con código $LASTEXITCODE."
}

$compiled = Join-Path $buildFolder 'Launcher DIY.exe'
if (-not (Test-Path -LiteralPath $compiled -PathType Leaf)) {
    throw 'La compilación no generó Launcher DIY.exe.'
}

[IO.Directory]::CreateDirectory($outputFolder) | Out-Null
if ($PokemonZxJar) {
    $tools = Join-Path $outputFolder 'RandomizadorPokemon'
    $java = Join-Path $tools 'Java'
    [IO.Directory]::CreateDirectory($java) | Out-Null
    Get-ChildItem -LiteralPath $runtime -Force | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $java -Recurse -Force
    }
    Copy-Item -LiteralPath $jar -Destination (Join-Path $tools 'PokeRandoZX.jar') -Force
    Get-ChildItem -LiteralPath $tools -Filter 'DiyPokemon*.class' -File | Remove-Item -Force
    Get-ChildItem -LiteralPath $bridgeBuild -Filter 'DiyPokemon*.class' -File | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $tools -Force
    }
    $changed = Join-Path $tools 'Boundless'
    if (Test-Path -LiteralPath $changed) { Remove-Item -LiteralPath $changed -Recurse -Force }
    Copy-Item -LiteralPath $boundlessBuild -Destination $changed -Recurse -Force
}

$pending = Join-Path $outputFolder ('.publicacion-' + [Guid]::NewGuid().ToString('N') + '.tmp')
try {
    [IO.File]::Copy($compiled, $pending)
    if (Test-Path -LiteralPath $executable -PathType Leaf) {
        [IO.File]::Replace($pending, $executable, [NullString]::Value)
    } else {
        [IO.File]::Move($pending, $executable)
    }
} catch {
    $cause = $_.Exception.GetBaseException()
    throw "No se pudo publicar en '$executable'. Cierra Launcher DIY si está abierto y comprueba el acceso a la carpeta. $($cause.Message)"
} finally {
    if (Test-Path -LiteralPath $pending -PathType Leaf) {
        [IO.File]::Delete($pending)
    }
}

# Si la aplicación estaba abierta, Windows aparta el programa anterior como «Launcher DIY.exe~RF….TMP» y no lo borra.
# Aquí se quitan esos restos; el que siga en uso se queda para la próxima publicación.
Get-ChildItem -LiteralPath $outputFolder -Filter 'Launcher DIY.exe~RF*.TMP' -File |
    Remove-Item -Force -ErrorAction SilentlyContinue

"Publicado en $executable"
