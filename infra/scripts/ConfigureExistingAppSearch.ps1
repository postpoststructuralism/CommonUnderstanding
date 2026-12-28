Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$env:AZURE_EXTENSION_DIR = Join-Path $env:TEMP 'cu-az-empty-extensions'
New-Item -ItemType Directory -Path $env:AZURE_EXTENSION_DIR -Force | Out-Null

$azdCommand = Get-Command azd -CommandType Application -ErrorAction SilentlyContinue
$azdPath = if ($azdCommand) {
    $azdCommand.Source
} else {
    Join-Path $env:LOCALAPPDATA 'Programs\Azure Dev CLI\azd.exe'
}
if (-not (Test-Path -LiteralPath $azdPath)) {
    throw 'Azure Developer CLI (azd) must be installed to read the deployment environment.'
}

$environmentValues = & $azdPath env get-values
if ($LASTEXITCODE -ne 0) {
    throw 'Failed to read AZD environment values.'
}

$configuration = @{}
foreach ($line in $environmentValues) {
    if ([string]::IsNullOrWhiteSpace($line)) { continue }
    $parts = $line.Split([char]'=', 2)
    if ($parts.Length -ne 2) { throw 'AZD returned an invalid environment entry.' }
    $name = $parts[0]
    $value = $parts[1]
    if ($value.Length -ge 2 -and
        (($value.StartsWith('"') -and $value.EndsWith('"')) -or
         ($value.StartsWith("'") -and $value.EndsWith("'")))) {
        $value = $value.Substring(1, $value.Length - 2)
    }
    $configuration[$name] = $value
}

$appName = $configuration['EXISTING_APP_NAME']
$resourceGroup = $configuration['EXISTING_APP_RESOURCE_GROUP']
$searchEndpoint = $configuration['PUBLIC_ARGUMENT_SEARCH_ENDPOINT']
$parsedEndpoint = $null
if ($appName -cne 'common-understanding-v2' -or $resourceGroup -cne 'CommonUnderstanding') {
    throw 'AZD values do not identify the approved populated Common Understanding app.'
}
if (-not [Uri]::TryCreate($searchEndpoint, [UriKind]::Absolute, [ref]$parsedEndpoint) -or
    $parsedEndpoint.Scheme -ne [Uri]::UriSchemeHttps -or
    $parsedEndpoint.Host -cne 'srch-cu-central-7f31.search.windows.net') {
    throw 'PUBLIC_ARGUMENT_SEARCH_ENDPOINT must be the approved HTTPS AI Search endpoint.'
}

$settings = @(
    'PublicArgumentSearch__Enabled=true'
    "PublicArgumentSearch__Endpoint=$searchEndpoint"
)
& az webapp config appsettings set `
    --name $appName `
    --resource-group $resourceGroup `
    --settings $settings `
    --output none
if ($LASTEXITCODE -ne 0) {
    throw 'Could not add the related-public-arguments Search settings to the populated app.'
}

Write-Output 'Configured related-public-arguments Search settings on the approved populated app.'
