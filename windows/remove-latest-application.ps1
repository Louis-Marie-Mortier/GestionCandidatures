param(
    [string]$ApplicationsDirectory
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($ApplicationsDirectory)) {
    $configPath = Join-Path $env:APPDATA "GestionCandidatures\config.json"
    if (-not (Test-Path -LiteralPath $configPath -PathType Leaf)) {
        throw "Configuration absente. Relancez windows\install.ps1 ou indiquez -ApplicationsDirectory."
    }

    $config = Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json
    $ApplicationsDirectory = $config.applicationsDirectory
}

if ([string]::IsNullOrWhiteSpace($ApplicationsDirectory) -or
    -not (Test-Path -LiteralPath $ApplicationsDirectory -PathType Container)) {
    throw "Le dossier des candidatures est introuvable."
}

$ApplicationsDirectory = [IO.Path]::GetFullPath($ApplicationsDirectory)
$mutex = New-Object System.Threading.Mutex($false, "Local\GestionCandidatures.UrlIndex")
$ownsMutex = $false

try {
    try {
        $ownsMutex = $mutex.WaitOne()
    }
    catch [System.Threading.AbandonedMutexException] {
        $ownsMutex = $true
    }

    $candidates = @()
    foreach ($folder in Get-ChildItem -LiteralPath $ApplicationsDirectory -Directory) {
        $metadataPath = Join-Path $folder.FullName "candidature.json"
        if (-not (Test-Path -LiteralPath $metadataPath -PathType Leaf)) {
            continue
        }

        $metadata = Get-Content -LiteralPath $metadataPath -Raw | ConvertFrom-Json
        if ([string]::IsNullOrWhiteSpace($metadata.url)) {
            throw "Le fichier '$metadataPath' ne contient pas d'URL valide."
        }

        $candidates += [PSCustomObject]@{
            Folder = $folder
            Metadata = $metadata
        }
    }

    if ($candidates.Count -eq 0) {
        Write-Host "Aucune candidature enregistrée avec un fichier candidature.json."
        return
    }

    $latest = $candidates |
        Sort-Object @{ Expression = { $_.Folder.CreationTimeUtc }; Descending = $true },
            @{ Expression = { $_.Folder.Name }; Descending = $true } |
        Select-Object -First 1

    $csvPath = Join-Path $ApplicationsDirectory "candidatures.csv"
    $csvRows = @()
    $removeCsvRow = $false
    if (Test-Path -LiteralPath $csvPath -PathType Leaf) {
        $csvContent = Get-Content -LiteralPath $csvPath -Raw -Encoding UTF8
        $headerLine = ($csvContent -split "\r?\n", 2)[0]
        $header = @($headerLine.Split(';') | ForEach-Object { $_.Trim().Trim('"') })
        $legacyHeader = @("dossier", "date_telechargement", "url", "site_emploi")
        $companyHeader = @("dossier", "date_telechargement", "url", "site_emploi", "entreprise")
        $currentHeader = @("dossier", "date_telechargement", "url", "site_emploi", "entreprise", "intitule_poste")
        if ($header.Count -ne $legacyHeader.Count -and
            $header.Count -ne $companyHeader.Count -and
            $header.Count -ne $currentHeader.Count) {
            throw "L'en-tete du fichier candidatures.csv est invalide."
        }
        $expectedHeader = if ($header.Count -eq $legacyHeader.Count) {
            $legacyHeader
        }
        elseif ($header.Count -eq $companyHeader.Count) {
            $companyHeader
        }
        else {
            $currentHeader
        }
        for ($index = 0; $index -lt $expectedHeader.Count; $index++) {
            if ($header[$index] -cne $expectedHeader[$index]) {
                throw "L'en-tete du fichier candidatures.csv est invalide."
            }
        }

        $csvRows = @(Import-Csv -LiteralPath $csvPath -Delimiter ';' -Encoding UTF8)
        $matchingRows = @($csvRows | Where-Object { $_.dossier -ceq $latest.Folder.Name })
        if ($matchingRows.Count -gt 1) {
            throw "Plusieurs lignes du fichier candidatures.csv correspondent au dossier le plus recent."
        }
        $removeCsvRow = $matchingRows.Count -eq 1
    }

    Write-Host "Derniere candidature : $($latest.Folder.Name)"
    Write-Host "Site d'emploi : $($latest.Metadata.siteEmploi)"
    Write-Host "Intitulé du poste : $($latest.Metadata.intitulePoste)"
    Write-Host "URL : $($latest.Metadata.url)"
    if ($removeCsvRow) {
        Write-Host "La ligne correspondante sera egalement retiree de candidatures.csv."
    }
    else {
        Write-Host "Aucune ligne correspondante ne figure dans candidatures.csv."
    }

    $confirmation = Read-Host "Pour supprimer definitivement cette candidature, tapez SUPPRIMER"
    if ($confirmation -cne "SUPPRIMER") {
        Write-Host "Suppression annulee."
        return
    }

    $folderPath = [IO.Path]::GetFullPath($latest.Folder.FullName)
    $parentPath = [IO.Path]::GetDirectoryName($folderPath)
    if (-not [string]::Equals(
        $parentPath,
        $ApplicationsDirectory,
        [StringComparison]::OrdinalIgnoreCase)) {
        throw "Le dossier cible n'est pas un sous-dossier direct du dossier des candidatures."
    }
    if (($latest.Folder.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw "Le dossier cible est un lien ou un point de montage ; suppression refusee."
    }

    $temporaryFolderName = ".suppression-" + [Guid]::NewGuid().ToString("N")
    $temporaryFolderPath = Join-Path $ApplicationsDirectory $temporaryFolderName
    $temporaryCsvPath = $null
    $backupCsvPath = $null
    $csvUpdated = $false
    try {
        if ($removeCsvRow) {
            $remainingRows = @($csvRows | Where-Object { $_.dossier -cne $latest.Folder.Name })
            if ($remainingRows.Count -gt 0) {
                $csvLines = @($remainingRows | ConvertTo-Csv -NoTypeInformation -Delimiter ';')
            }
            else {
                $csvLines = @((@($expectedHeader | ForEach-Object { '"' + $_ + '"' }) -join ';'))
            }
            $updatedCsv = [string]::Join([Environment]::NewLine, $csvLines) + [Environment]::NewLine
            $temporaryCsvPath = $csvPath + "." + [Guid]::NewGuid().ToString("N") + ".tmp"
            $backupCsvPath = $csvPath + "." + [Guid]::NewGuid().ToString("N") + ".bak"
            [IO.File]::WriteAllText($temporaryCsvPath, $updatedCsv, (New-Object System.Text.UTF8Encoding($true)))
        }

        [IO.Directory]::Move($folderPath, $temporaryFolderPath)
        if ($removeCsvRow) {
            [IO.File]::Replace($temporaryCsvPath, $csvPath, $backupCsvPath)
            $csvUpdated = $true
        }

        [IO.Directory]::Delete($temporaryFolderPath, $true)
        if ($csvUpdated) {
            [IO.File]::Delete($backupCsvPath)
        }
        Write-Host "Candidature supprimee."
    }
    catch {
        if (-not $csvUpdated -and (Test-Path -LiteralPath $temporaryFolderPath -PathType Container)) {
            try {
                [IO.Directory]::Move($temporaryFolderPath, $folderPath)
            }
            catch {
                throw "La suppression a echoue et le dossier n'a pas pu etre remis en place. Dossier restant : '$temporaryFolderPath'. Erreur : $($_.Exception.Message)"
            }
        }
        elseif ($csvUpdated -and (Test-Path -LiteralPath $temporaryFolderPath -PathType Container)) {
            throw "La ligne CSV a ete retiree, mais le dossier temporaire n'a pas pu etre supprime : '$temporaryFolderPath'. Erreur : $($_.Exception.Message)"
        }
        throw
    }
    finally {
        if ($temporaryCsvPath -and (Test-Path -LiteralPath $temporaryCsvPath -PathType Leaf)) {
            Remove-Item -LiteralPath $temporaryCsvPath -ErrorAction Stop
        }
        if ($backupCsvPath -and (Test-Path -LiteralPath $backupCsvPath -PathType Leaf) -and
            -not (Test-Path -LiteralPath $temporaryFolderPath -PathType Container)) {
            Remove-Item -LiteralPath $backupCsvPath -ErrorAction Stop
        }
    }
}
finally {
    if ($ownsMutex) {
        $mutex.ReleaseMutex()
    }
    $mutex.Dispose()
}
