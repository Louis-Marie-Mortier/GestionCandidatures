param(
    [Parameter(Mandatory = $true)]
    [string]$LibPath,
    [Parameter(Mandatory = $true)]
    [string]$UsrInfoFormPath,
    [Parameter(Mandatory = $true)]
    [string]$JobInfoFormPath
)

$ErrorActionPreference = "Stop"

$modelsSourcePath = Join-Path $PSScriptRoot "host-models.cs"
$userInfoSourcePath = Join-Path $PSScriptRoot "user-info-fill.cs"
$jobInfoSourcePath = Join-Path $PSScriptRoot "host.cs"
foreach ($sourcePath in @($modelsSourcePath, $userInfoSourcePath, $jobInfoSourcePath)) {
    if (-not (Test-Path -LiteralPath $sourcePath -PathType Leaf)) {
        throw "Un fichier source du compagnon est introuvable : $sourcePath"
    }
}

$LibPath = [IO.Path]::GetFullPath($LibPath)
$UsrInfoFormPath = [IO.Path]::GetFullPath($UsrInfoFormPath)
$JobInfoFormPath = [IO.Path]::GetFullPath($JobInfoFormPath)
$outputs = @($LibPath, $UsrInfoFormPath, $JobInfoFormPath)
foreach ($output in $outputs) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($output))
}

$modelsSource = Get-Content -LiteralPath $modelsSourcePath -Raw -Encoding UTF8
Add-Type -TypeDefinition $modelsSource `
    -Language CSharp `
    -OutputAssembly $LibPath `
    -OutputType "Library" `
    -ReferencedAssemblies @("System.Runtime.Serialization.dll", "System.Xml.dll") `
    -ErrorAction Stop

$sharedReferences = @(
    "System.Runtime.Serialization.dll",
    "System.Xml.dll",
    "System.Windows.Forms.dll",
    "System.Drawing.dll",
    "System.Core.dll",
    [IO.Path]::GetFullPath($LibPath)
)
$userInfoSource = Get-Content -LiteralPath $userInfoSourcePath -Raw -Encoding UTF8
Add-Type -TypeDefinition $userInfoSource `
    -Language CSharp `
    -OutputAssembly $UsrInfoFormPath `
    -OutputType "WindowsApplication" `
    -ReferencedAssemblies $sharedReferences `
    -ErrorAction Stop

$jobInfoSource = Get-Content -LiteralPath $jobInfoSourcePath -Raw -Encoding UTF8
Add-Type -TypeDefinition $jobInfoSource `
    -Language CSharp `
    -OutputAssembly $JobInfoFormPath `
    -OutputType "ConsoleApplication" `
    -ReferencedAssemblies $sharedReferences `
    -ErrorAction Stop

foreach ($output in $outputs) {
    if (-not (Test-Path -LiteralPath $output -PathType Leaf)) {
        throw "La compilation n'a pas produit le fichier attendu : $output"
    }
}
