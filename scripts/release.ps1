<#
.SYNOPSIS
    Publica un nuevo GHG-AntiCheat.exe en GitHub y lo activa en la API.

.DESCRIPTION
    Hace todo el circuito de una release:
      1. Calcula SHA-256 y tamano del .exe.
      2. Crea (o reutiliza) el release vX.Y.Z en GitHub y sube el asset.
      3. Llama a POST /api/v1/admin/release para activarlo en D1.

    No hace falta tocar la web: el boton usa el release activo de la API
    y el fallback siempre apunta a GitHub "latest".

.EXAMPLE
    $env:GITHUB_TOKEN = "ghp_..."
    $env:GHG_ADMIN_KEY = "..."
    .\scripts\release.ps1 -Version 1.0.2 -Exe .\anticheat\publish\GHG.AntiCheat.exe -Notes "Correcciones"

.EXAMPLE
    # Si ya subiste el .exe a otro lado, solo activalo en la API:
    .\scripts\release.ps1 -Version 1.0.2 -Exe .\GHG.AntiCheat.exe -SkipGitHub -Url "https://.../GHG-AntiCheat.exe"
#>
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [Parameter(Mandatory = $true)][string]$Exe,
    [string]$Notes = "",
    [string]$Repo = "FedericoFantacone/ghg",
    [string]$ApiBase = "https://api.granhermanogaming.com",
    [string]$AssetName = "GHG-AntiCheat.exe",
    [string]$AdminKey = $env:GHG_ADMIN_KEY,
    [string]$GitHubToken = $env:GITHUB_TOKEN,
    [string]$Url = "",
    [switch]$SkipGitHub,
    [switch]$SkipAdmin
)

$ErrorActionPreference = "Stop"

$Version = ($Version.Trim() -replace '^[vV]', '')
if ($Version -notmatch '^\d+(\.\d+){1,3}(-[A-Za-z0-9.-]+)?$') {
    throw "Version invalida: $Version (ejemplo: 1.0.2)"
}

$ExePath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Exe)
if (-not (Test-Path $ExePath -PathType Leaf)) {
    throw "No existe el archivo: $Exe"
}

$hash = (Get-FileHash $ExePath -Algorithm SHA256).Hash.ToLowerInvariant()
$size = (Get-Item $ExePath).Length
$tag = "v$Version"
if (-not $Url) {
    $Url = "https://github.com/$Repo/releases/download/$tag/$AssetName"
}

Write-Host "Version : $Version"
Write-Host "Archivo : $ExePath"
Write-Host "SHA256  : $hash"
Write-Host "Tamano  : $size"
Write-Host "URL     : $Url"

if (-not $SkipGitHub) {
    if (-not $GitHubToken) {
        # Intentar usar el token que ya tiene guardado Git Credential Manager.
        $env:GIT_TERMINAL_PROMPT = "0"
        try {
            $cred = "protocol=https`nhost=github.com`n`n" | git credential fill 2>$null
            if ($cred) {
                $line = ($cred | Select-String '^password=').Line
                if ($line) { $GitHubToken = ($line -replace '^password=', '').Trim() }
            }
        } catch { }
    }
    if (-not $GitHubToken) {
        throw "Falta GITHUB_TOKEN. Definilo con: `$env:GITHUB_TOKEN = '...'"
    }

    $headers = @{
        Authorization = "Bearer $GitHubToken"
        Accept        = "application/vnd.github+json"
        "User-Agent"  = "GHG-Release"
    }

    $release = $null
    try {
        $release = Invoke-RestMethod -Uri "https://api.github.com/repos/$Repo/releases/tags/$tag" -Headers $headers -Method Get
    } catch {
        $status = 0
        if ($_.Exception.Response) { $status = [int]$_.Exception.Response.StatusCode }
        if ($status -ne 404) { throw }
    }

    if (-not $release) {
        Write-Host "Creando release $tag..."
        $body = @{
            tag_name   = $tag
            name       = "GHG AntiCheat $tag"
            body       = $Notes
            draft      = $false
            prerelease = $false
        } | ConvertTo-Json
        $release = Invoke-RestMethod -Uri "https://api.github.com/repos/$Repo/releases" -Headers $headers -Method Post -ContentType "application/json" -Body $body
    }

    $existing = @($release.assets | Where-Object { $_.name -eq $AssetName })
    foreach ($asset in $existing) {
        Write-Host "Borrando asset existente $($asset.name)..."
        Invoke-RestMethod -Uri "https://api.github.com/repos/$Repo/releases/assets/$($asset.id)" -Headers $headers -Method Delete | Out-Null
    }

    Write-Host "Subiendo $AssetName..."
    $uploadUrl = "https://uploads.github.com/repos/$Repo/releases/$($release.id)/assets?name=$([uri]::EscapeDataString($AssetName))"
    $uploaded = Invoke-RestMethod -Uri $uploadUrl -Headers $headers -Method Post -ContentType "application/octet-stream" -InFile $ExePath
    Write-Host "Asset subido: $($uploaded.name) ($($uploaded.size) bytes)"
} else {
    Write-Host "GitHub omitido (-SkipGitHub)."
}

if (-not $SkipAdmin) {
    if (-not $AdminKey) {
        $secure = Read-Host "ADMIN_KEY" -AsSecureString
        $AdminKey = [Runtime.InteropServices.Marshal]::PtrToStringAuto(
            [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
        )
    }
    if (-not $AdminKey) {
        throw "Falta ADMIN_KEY. Definila con: `$env:GHG_ADMIN_KEY = '...'"
    }

    $body = @{
        version = $Version
        url     = $Url
        sha256  = $hash
        size    = $size
        notes   = $Notes
    } | ConvertTo-Json

    Write-Host "Publicando en $ApiBase..."
    $result = Invoke-RestMethod -Uri "$ApiBase/api/v1/admin/release" -Method Post -Headers @{ Authorization = "Bearer $AdminKey" } -ContentType "application/json" -Body $body
    Write-Host "OK: $($result.release.version) activo."
} else {
    Write-Host "API omitida (-SkipAdmin)."
}

Write-Host ""
Write-Host "Listo. El boton de la web y el actualizador ya usan esta version."
