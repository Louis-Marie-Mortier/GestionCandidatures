$ErrorActionPreference = "Stop"

$hostName = "com.gestioncandidatures.native"
$extensionId = "gestioncandidatures@example.com"
$installDirectory = Join-Path $env:APPDATA "GestionCandidatures"
$configPath = Join-Path $installDirectory "config.json"
$hostScriptPath = Join-Path $installDirectory "host.ps1"
$nativeManifestPath = Join-Path $installDirectory "native-host-manifest.json"
$administrativeDirectory = Join-Path $env:USERPROFILE "Documents\administratifs"
$defaultApplicationsDirectory = Join-Path $administrativeDirectory "2599_premier-emploi"
$defaultLetterTemplate = Join-Path $administrativeDirectory "CV_lettre_generique\lettre_de_motivation_Louis-Marie_Mortier.odt"
$applicationsDirectory = Read-Host "Dossier ou enregistrer les candidatures [$defaultApplicationsDirectory]"
$letterTemplate = Read-Host "Chemin complet du modele de lettre [$defaultLetterTemplate]"

if ([string]::IsNullOrWhiteSpace($applicationsDirectory)) {
    $applicationsDirectory = $defaultApplicationsDirectory
}
if ([string]::IsNullOrWhiteSpace($letterTemplate)) {
    $letterTemplate = $defaultLetterTemplate
}

$applicationsDirectory = [Environment]::ExpandEnvironmentVariables($applicationsDirectory.Trim('"'))
$letterTemplate = [Environment]::ExpandEnvironmentVariables($letterTemplate.Trim('"'))
if ([string]::IsNullOrWhiteSpace($applicationsDirectory)) {
    throw "Le dossier des candidatures est obligatoire."
}
if ([string]::IsNullOrWhiteSpace($letterTemplate) -or
    -not (Test-Path -LiteralPath $letterTemplate -PathType Leaf)) {
    throw "Le modele indique est introuvable."
}
if (-not [IO.Path]::IsPathRooted($applicationsDirectory)) {
    throw "Le dossier des candidatures doit etre un chemin absolu."
}
if (-not [IO.Path]::IsPathRooted($letterTemplate)) {
    throw "Le modele de lettre doit etre un chemin absolu."
}

[void][IO.Directory]::CreateDirectory($applicationsDirectory)
[void][IO.Directory]::CreateDirectory($installDirectory)
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "host.ps1") -Destination $hostScriptPath -Force

$config = @{
    applicationsDirectory = $applicationsDirectory
    letterTemplate = $letterTemplate
} | ConvertTo-Json -Depth 3
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[IO.File]::WriteAllText($configPath, $config, $utf8NoBom)

$powershellPath = Join-Path $env:WINDIR "System32\WindowsPowerShell\v1.0\powershell.exe"
$nativeManifest = @{
    name = $hostName
    description = "Enregistre une candidature et copie le modele de lettre."
    path = $powershellPath
    type = "stdio"
    allowed_extensions = @($extensionId)
    args = @(
        "-NoLogo",
        "-NoProfile",
        "-NonInteractive",
        "-ExecutionPolicy",
        "Bypass",
        "-File",
        $hostScriptPath
    )
} | ConvertTo-Json -Depth 4
[IO.File]::WriteAllText($nativeManifestPath, $nativeManifest, $utf8NoBom)

$registryPath = "HKCU:\Software\Mozilla\NativeMessagingHosts\$hostName"
[void](New-Item -Path $registryPath -Force)
Set-Item -Path $registryPath -Value $nativeManifestPath

Write-Host ""
Write-Host "Compagnon installe."
Write-Host "Dossier des candidatures : $applicationsDirectory"
Write-Host "Modele de lettre : $letterTemplate"
Write-Host "Pour une installation Firefox permanente, signez puis installez l'extension (voir README.md)."
