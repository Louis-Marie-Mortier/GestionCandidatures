$ErrorActionPreference = "Stop"

$hostName = "com.gestioncandidatures.native"
$extensionId = "gestioncandidatures@example.com"
$installDirectory = Join-Path $env:APPDATA "GestionCandidatures"
$configPath = Join-Path $installDirectory "config.json"
$hostExecutablePath = Join-Path $installDirectory "GestionCandidaturesHost.exe"
$nativeManifestPath = Join-Path $installDirectory "native-host-manifest.json"
$placeholderScriptPath = Join-Path $installDirectory "replace-letter-placeholders.py"
$registryScriptPath = Join-Path $installDirectory "manage-applications-ods.py"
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

$libreOfficeProgramDirectories = @()
if ($env:ProgramFiles) {
    $libreOfficeProgramDirectories += (Join-Path $env:ProgramFiles "LibreOffice\program")
}
if (${env:ProgramFiles(x86)}) {
    $libreOfficeProgramDirectories += (Join-Path ${env:ProgramFiles(x86)} "LibreOffice\program")
}
$sofficeCommand = Get-Command "soffice.exe" -ErrorAction SilentlyContinue
if ($sofficeCommand) {
    $libreOfficeProgramDirectories += [IO.Path]::GetDirectoryName($sofficeCommand.Source)
}
$libreOfficeProgramDirectory = $libreOfficeProgramDirectories |
    Where-Object {
        (Test-Path -LiteralPath (Join-Path $_ "soffice.exe") -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $_ "python.exe") -PathType Leaf)
    } |
    Select-Object -First 1
if (-not $libreOfficeProgramDirectory) {
    throw "LibreOffice avec Python UNO est requis pour personnaliser le modele. Installez LibreOffice puis relancez windows\install.ps1."
}
$libreOfficeExecutable = Join-Path $libreOfficeProgramDirectory "soffice.exe"
$libreOfficePython = Join-Path $libreOfficeProgramDirectory "python.exe"
$placeholderScriptSource = Join-Path $PSScriptRoot "replace-letter-placeholders.py"
if (-not (Test-Path -LiteralPath $placeholderScriptSource -PathType Leaf)) {
    throw "Le script de personnalisation UNO est introuvable."
}
$registryScriptSource = Join-Path $PSScriptRoot "manage-applications-ods.py"
if (-not (Test-Path -LiteralPath $registryScriptSource -PathType Leaf)) {
    throw "Le script UNO de gestion du registre est introuvable."
}

[void][IO.Directory]::CreateDirectory($applicationsDirectory)
[void][IO.Directory]::CreateDirectory($installDirectory)
Copy-Item -LiteralPath $placeholderScriptSource -Destination $placeholderScriptPath -Force
Copy-Item -LiteralPath $registryScriptSource -Destination $registryScriptPath -Force

$hostSource = Get-Content -LiteralPath (Join-Path $PSScriptRoot "host.cs") -Raw -Encoding UTF8
Add-Type -TypeDefinition $hostSource `
    -Language CSharp `
    -OutputAssembly $hostExecutablePath `
    -OutputType ConsoleApplication `
    -ReferencedAssemblies "System.Runtime.Serialization.dll", "System.Xml.dll", "System.Windows.Forms.dll", "System.Drawing.dll" `
    -ErrorAction Stop

$config = @{
    applicationsDirectory = $applicationsDirectory
    letterTemplate = $letterTemplate
    libreOfficeExecutable = $libreOfficeExecutable
    libreOfficePython = $libreOfficePython
    placeholderScript = $placeholderScriptPath
    registryScript = $registryScriptPath
} | ConvertTo-Json -Depth 3
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[IO.File]::WriteAllText($configPath, $config, $utf8NoBom)

$nativeManifest = @{
    name = $hostName
    description = "Enregistre une candidature et copie le modele de lettre."
    path = $hostExecutablePath
    type = "stdio"
    allowed_extensions = @($extensionId)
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
