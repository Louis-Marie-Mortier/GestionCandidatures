param(
    [Parameter(Mandatory = $true)]
    [string]$OutputPath
)

$ErrorActionPreference = "Stop"

$sourcePath = Join-Path $PSScriptRoot "host.cs"
if (-not (Test-Path -LiteralPath $sourcePath -PathType Leaf)) {
    throw "Le code source du compagnon est introuvable : $sourcePath"
}

$outputPath = [IO.Path]::GetFullPath($OutputPath)
$outputDirectory = [IO.Path]::GetDirectoryName($outputPath)
[void][IO.Directory]::CreateDirectory($outputDirectory)

$hostSource = Get-Content -LiteralPath $sourcePath -Raw -Encoding UTF8
Add-Type -TypeDefinition $hostSource `
    -Language CSharp `
    -OutputAssembly $outputPath `
    -OutputType ConsoleApplication `
    -ReferencedAssemblies "System.Runtime.Serialization.dll", "System.Xml.dll", "System.Windows.Forms.dll", "System.Drawing.dll" `
    -ErrorAction Stop

if (-not (Test-Path -LiteralPath $outputPath -PathType Leaf)) {
    throw "La compilation n'a pas produit l'executable attendu : $outputPath"
}
