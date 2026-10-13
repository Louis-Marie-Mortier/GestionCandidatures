$ErrorActionPreference = "Stop"

$configPath = Join-Path $env:APPDATA "GestionCandidatures\config.json"
$maxMessageLength = 67108864
$utf8 = New-Object System.Text.UTF8Encoding($false, $true)
$inputStream = [Console]::OpenStandardInput()
$outputStream = [Console]::OpenStandardOutput()

function Read-NativeMessage {
    $header = New-Object byte[] 4
    $read = $inputStream.Read($header, 0, 4)
    if ($read -eq 0) {
        return $null
    }

    while ($read -lt 4) {
        $count = $inputStream.Read($header, $read, 4 - $read)
        if ($count -eq 0) {
            throw "En-tete Native Messaging incomplet."
        }
        $read += $count
    }

    $length = [BitConverter]::ToInt32($header, 0)
    if ($length -lt 0 -or $length -gt $maxMessageLength) {
        throw "La page depasse la taille maximale autorisee."
    }

    $payload = New-Object byte[] $length
    $read = 0
    while ($read -lt $length) {
        $count = $inputStream.Read($payload, $read, $length - $read)
        if ($count -eq 0) {
            throw "Message Native Messaging incomplet."
        }
        $read += $count
    }

    return $utf8.GetString($payload)
}

function Send-NativeMessage($response) {
    $json = ConvertTo-Json -InputObject $response -Compress -Depth 5
    $payload = $utf8.GetBytes($json)
    $header = [BitConverter]::GetBytes([int]$payload.Length)
    $outputStream.Write($header, 0, $header.Length)
    $outputStream.Write($payload, 0, $payload.Length)
    $outputStream.Flush()
}

function Get-SafeName([string]$name) {
    $safeName = $name -replace '[<>:"/\\|?*\x00-\x1F]', "_"
    $safeName = $safeName -replace '\s+', " "
    $safeName = $safeName.Trim().TrimEnd([char[]]@(".", " "))
    if ($safeName.Length -gt 80) {
        $safeName = $safeName.Substring(0, 80).TrimEnd([char[]]@(".", " "))
    }
    if ([string]::IsNullOrWhiteSpace($safeName)) {
        $safeName = "Candidature"
    }
    if ($safeName -match '^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\..*)?$') {
        $safeName = "_" + $safeName
    }
    return $safeName
}

function Save-Candidature($request) {
    if (-not (Test-Path -LiteralPath $configPath -PathType Leaf)) {
        throw "Configuration absente. Lancez d'abord windows\install.ps1."
    }
    if (-not $request -or $request.html -isnot [string] -or [string]::IsNullOrWhiteSpace($request.html)) {
        throw "Firefox n'a fourni aucun contenu HTML."
    }

    $config = Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json
    if ([string]::IsNullOrWhiteSpace($config.applicationsDirectory)) {
        throw "Le dossier des candidatures n'est pas configure."
    }
    if ([string]::IsNullOrWhiteSpace($config.letterTemplate) -or
        -not (Test-Path -LiteralPath $config.letterTemplate -PathType Leaf)) {
        throw "Le modele de lettre configure est introuvable."
    }

    $title = Get-SafeName ([string]$request.title)
    $timestamp = Get-Date -Format "yyyy-MM-dd_HH-mm-ss"
    $baseFolderName = "$timestamp - $title"
    $applicationsDirectory = [Environment]::ExpandEnvironmentVariables([string]$config.applicationsDirectory)
    $templatePath = [Environment]::ExpandEnvironmentVariables([string]$config.letterTemplate)
    [void][IO.Directory]::CreateDirectory($applicationsDirectory)

    $folderName = $baseFolderName
    $folderPath = Join-Path $applicationsDirectory $folderName
    $suffix = 2
    while (Test-Path -LiteralPath $folderPath) {
        $folderName = "$baseFolderName ($suffix)"
        $folderPath = Join-Path $applicationsDirectory $folderName
        $suffix++
    }

    [void][IO.Directory]::CreateDirectory($folderPath)
    $pagePath = Join-Path $folderPath "$title.html"
    $letterPath = Join-Path $folderPath ([IO.Path]::GetFileName($templatePath))
    [IO.File]::WriteAllText($pagePath, [string]$request.html, $utf8)
    [void](Copy-Item -LiteralPath $templatePath -Destination $letterPath)
    $letter = Get-Item -LiteralPath $letterPath
    if ($letter.IsReadOnly) {
        $letter.IsReadOnly = $false
    }
    Start-Process -FilePath $letterPath

    return @{
        ok = $true
        folderName = $folderName
    }
}

while ($true) {
    try {
        $message = Read-NativeMessage
        if ($null -eq $message) {
            break
        }

        try {
            $request = ConvertFrom-Json -InputObject $message
            $response = Save-Candidature $request
        }
        catch {
            $response = @{
                ok = $false
                error = $_.Exception.Message
            }
        }
        Send-NativeMessage $response
    }
    catch {
        [Console]::Error.WriteLine($_.Exception.Message)
        break
    }
}
