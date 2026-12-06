# Compila el módulo nativo GHGClient.dll (x86) usando Zig.
#
# Uso:
#   powershell -ExecutionPolicy Bypass -File .\build-native.ps1
#   powershell -ExecutionPolicy Bypass -File .\build-native.ps1 -Zig "C:\ruta\zig.exe"
#
# El resultado se copia a src\GHG.AntiCheat\native\GHGClient.dll para que el
# cliente lo incluya en la publicación. Zig se puede descargar desde
# https://ziglang.org/download/ (build x86_64 de Windows).

param(
    [string]$Zig = $env:ZIG,
    [switch]$KeepBuild
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$source = Join-Path $root "native\ghg_client.c"
$outputDir = Join-Path $root "src\GHG.AntiCheat\native"
$output = Join-Path $outputDir "GHGClient.dll"

if (-not (Test-Path $source)) {
    throw "No se encontró el código fuente: $source"
}

if (-not $Zig) {
    $candidates = @(
        "zig",
        "C:\Program Files\zig\zig.exe",
        (Join-Path $env:TEMP "opencode\zig\zig-windows-x86-0.14.0\zig.exe"),
        "C:\Users\fede2\AppData\Local\Temp\opencode\zig\zig-windows-x86-0.14.0\zig.exe"
    )

    foreach ($candidate in $candidates) {
        if (Test-Path $candidate -PathType Leaf) {
            $Zig = (Resolve-Path $candidate).Path
            break
        }
    }

    if (-not $Zig) {
        $command = Get-Command zig -ErrorAction SilentlyContinue
        if ($command) { $Zig = $command.Source }
    }
}

if (-not $Zig) {
    throw "No se encontró zig.exe. Pasá la ruta con -Zig o definí la variable ZIG."
}

New-Item -ItemType Directory -Path $outputDir -Force | Out-Null

Write-Host "Compilando GHGClient.dll (x86) con Zig..." -ForegroundColor Cyan
Write-Host "  zig:    $Zig"
Write-Host "  origen: $source"
Write-Host "  salida: $output"

& $Zig cc -target x86-windows-gnu -shared -O2 -Wall -Wextra -o $output $source

if ($LASTEXITCODE -ne 0) {
    throw "La compilación nativa falló con código $LASTEXITCODE."
}

$file = Get-Item $output
Write-Host "OK · $($file.Name) · $([math]::Round($file.Length / 1KB, 1)) KB" -ForegroundColor Green
