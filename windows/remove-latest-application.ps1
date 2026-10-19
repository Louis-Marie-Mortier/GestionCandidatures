param(
    [string]$ApplicationsDirectory
)

$ErrorActionPreference = "Stop"

$configPath = Join-Path $env:APPDATA "GestionCandidatures\config.json"
if (-not (Test-Path -LiteralPath $configPath -PathType Leaf)) {
    throw "Configuration absente. Relancez windows\install.ps1 ou indiquez -ApplicationsDirectory."
}
$config = Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json

if ([string]::IsNullOrWhiteSpace($ApplicationsDirectory)) {
    $ApplicationsDirectory = $config.applicationsDirectory
}
if ([string]::IsNullOrWhiteSpace($ApplicationsDirectory) -or
    -not (Test-Path -LiteralPath $ApplicationsDirectory -PathType Container)) {
    throw "Le dossier des candidatures est introuvable."
}
if ([string]::IsNullOrWhiteSpace($config.libreOfficePython) -or
    -not (Test-Path -LiteralPath $config.libreOfficePython -PathType Leaf) -or
    [string]::IsNullOrWhiteSpace($config.libreOfficeExecutable) -or
    -not (Test-Path -LiteralPath $config.libreOfficeExecutable -PathType Leaf) -or
    [string]::IsNullOrWhiteSpace($config.registryScript) -or
    -not (Test-Path -LiteralPath $config.registryScript -PathType Leaf)) {
    throw "LibreOffice et son script UNO de gestion du registre sont requis. Relancez windows\install.ps1."
}

$ApplicationsDirectory = [IO.Path]::GetFullPath($ApplicationsDirectory)
$odsPath = Join-Path $ApplicationsDirectory "candidatures.ods"
$mutex = New-Object System.Threading.Mutex($false, "Local\GestionCandidatures.UrlIndex")
$ownsMutex = $false

function Invoke-RegistryOperation {
    param(
        [string]$Operation,
        [object]$Payload
    )

    $payloadJson = "null"
    if ($null -ne $Payload) {
        $payloadJson = ConvertTo-Json -InputObject $Payload -Compress -Depth 5
    }
    $payloadBase64 = [Convert]::ToBase64String(
        [Text.Encoding]::UTF8.GetBytes($payloadJson))
    $output = & $config.libreOfficePython `
        $config.registryScript `
        $config.libreOfficeExecutable `
        $Operation `
        $odsPath `
        $payloadBase64 2>&1
    $exitCode = $LASTEXITCODE
    $outputText = [string]::Join([Environment]::NewLine, @($output))
    if ($exitCode -ne 0) {
        throw "Le traitement UNO du registre a echoue : $outputText"
    }
    try {
        return (ConvertFrom-Json -InputObject $outputText)
    }
    catch {
        throw "Le traitement UNO du registre a retourne une reponse invalide : $outputText"
    }
}

try {
    try {
        $ownsMutex = $mutex.WaitOne()
    }
    catch [System.Threading.AbandonedMutexException] {
        $ownsMutex = $true
    }

    $applications = @(Invoke-RegistryOperation -Operation "list" -Payload $null)
    if ($applications.Count -eq 0) {
        Write-Host "Aucune candidature n'est enregistree dans candidatures.ods."
        return
    }

    $indexedRows = @()
    foreach ($row in $applications) {
        if ([string]::IsNullOrWhiteSpace($row.folderName) -or
            [string]::IsNullOrWhiteSpace($row.url)) {
            throw "Une ligne du classeur candidatures.ods ne contient pas de dossier ou d'URL."
        }
        $downloadedAt = [DateTime]::MinValue
        if (-not [DateTime]::TryParseExact(
            $row.dateDownloaded,
            "yyyy-MM-dd HH:mm:ss",
            [Globalization.CultureInfo]::InvariantCulture,
            [Globalization.DateTimeStyles]::None,
            [ref]$downloadedAt)) {
            throw "La date d'une candidature dans candidatures.ods est invalide."
        }
        $indexedRows += [PSCustomObject]@{
            Row = $row
            DateDownloaded = $downloadedAt
        }
    }

    $latest = $indexedRows |
        Sort-Object @{ Expression = { $_.DateDownloaded }; Descending = $true },
            @{ Expression = { $_.Row.folderName }; Descending = $true } |
        Select-Object -First 1
    $latestRow = $latest.Row
    $folderPath = [IO.Path]::GetFullPath((Join-Path $ApplicationsDirectory $latestRow.folderName))
    $parentPath = [IO.Path]::GetDirectoryName($folderPath)
    if (-not [string]::Equals(
        $parentPath,
        $ApplicationsDirectory,
        [StringComparison]::OrdinalIgnoreCase)) {
        throw "Le dossier cible n'est pas un sous-dossier direct du dossier des candidatures."
    }
    if (-not (Test-Path -LiteralPath $folderPath -PathType Container)) {
        throw "Le dossier '$($latestRow.folderName)' indique par le classeur est introuvable."
    }
    $latestFolder = Get-Item -LiteralPath $folderPath
    if (($latestFolder.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw "Le dossier cible est un lien ou un point de montage ; suppression refusee."
    }

    $matchingRows = @($applications | Where-Object { $_.folderName -ceq $latestRow.folderName })
    if ($matchingRows.Count -gt 1) {
        throw "Plusieurs lignes du classeur candidatures.ods correspondent au dossier le plus recent."
    }
    Write-Host "Derniere candidature : $($latestRow.folderName)"
    Write-Host "Site d'emploi : $($latestRow.siteEmploi)"
    Write-Host "Intitulé du poste : $($latestRow.intitulePoste)"
    Write-Host "URL : $($latestRow.url)"
    Write-Host "La ligne correspondante sera egalement retiree de candidatures.ods."

    $confirmation = Read-Host "Pour supprimer definitivement cette candidature, tapez SUPPRIMER"
    if ($confirmation -cne "SUPPRIMER") {
        Write-Host "Suppression annulee."
        return
    }

    $folderPath = [IO.Path]::GetFullPath($latestFolder.FullName)
    $parentPath = [IO.Path]::GetDirectoryName($folderPath)
    if (-not [string]::Equals(
        $parentPath,
        $ApplicationsDirectory,
        [StringComparison]::OrdinalIgnoreCase)) {
        throw "Le dossier cible n'est pas un sous-dossier direct du dossier des candidatures."
    }
    if (($latestFolder.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw "Le dossier cible est un lien ou un point de montage ; suppression refusee."
    }

    $temporaryFolderName = ".suppression-" + [Guid]::NewGuid().ToString("N")
    $temporaryFolderPath = Join-Path $ApplicationsDirectory $temporaryFolderName
    $odsUpdated = $false
    try {
        [IO.Directory]::Move($folderPath, $temporaryFolderPath)
        [void](Invoke-RegistryOperation -Operation "remove" -Payload $latestRow.folderName)
        $odsUpdated = $true
        [IO.Directory]::Delete($temporaryFolderPath, $true)
        Write-Host "Candidature supprimee."
    }
    catch {
        if (-not $odsUpdated -and
            (Test-Path -LiteralPath $temporaryFolderPath -PathType Container)) {
            try {
                [IO.Directory]::Move($temporaryFolderPath, $folderPath)
            }
            catch {
                throw "La suppression a echoue et le dossier n'a pas pu etre remis en place. Dossier restant : '$temporaryFolderPath'. Erreur : $($_.Exception.Message)"
            }
        }
        elseif ($odsUpdated -and
            (Test-Path -LiteralPath $temporaryFolderPath -PathType Container)) {
            throw "La ligne ODS a ete retiree, mais le dossier temporaire n'a pas pu etre supprime : '$temporaryFolderPath'. Erreur : $($_.Exception.Message)"
        }
        throw
    }
}
finally {
    if ($ownsMutex) {
        $mutex.ReleaseMutex()
    }
    $mutex.Dispose()
}
