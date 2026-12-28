[CmdletBinding()]
param(
    [ValidatePattern('^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$')]
    [string]$ImageTag = ('milestone-' + [DateTime]::UtcNow.ToString('yyyyMMddHHmmss'))
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$env:AZURE_EXTENSION_DIR = Join-Path $env:TEMP 'cu-az-empty-extensions'

$azdCommand = Get-Command azd -CommandType Application -ErrorAction SilentlyContinue
$azdPath = if ($azdCommand) {
    $azdCommand.Source
} else {
    Join-Path $env:LOCALAPPDATA 'Programs\Azure Dev CLI\azd.exe'
}
if (-not (Test-Path -LiteralPath $azdPath)) {
    throw 'Azure Developer CLI (azd) must be installed to read the deployment environment.'
}

$AzdEnvironment = & $azdPath env get-values
if ($LASTEXITCODE -ne 0) {
    throw 'Failed to read AZD environment values.'
}

foreach ($line in $AzdEnvironment) {
    if ([string]::IsNullOrWhiteSpace($line)) { continue }
    $name, $value = $line.Split('=', 2)
    if ($null -eq $value) {
        throw 'AZD returned an invalid environment entry.'
    }
    if ($value.Length -ge 2 -and
        (($value.StartsWith('"') -and $value.EndsWith('"')) -or
         ($value.StartsWith("'") -and $value.EndsWith("'")))) {
        $value = $value.Substring(1, $value.Length - 2)
    }
    Set-Item "env:$name" $value
}

$subscriptionId = $env:AZURE_SUBSCRIPTION_ID
$resourceGroup = $env:AZURE_RESOURCE_GROUP
$registryName = $env:AZURE_CONTAINER_REGISTRY_NAME
$registryEndpoint = $env:AZURE_CONTAINER_REGISTRY_ENDPOINT
$vmName = $env:VM_NAME

$approvedTarget = -not [string]::IsNullOrWhiteSpace($subscriptionId) -and
    $resourceGroup -ceq 'rg-common-understanding-dev-bb19' -and
    $registryName -ceq 'crcommonunderstandingdevbb19' -and
    $vmName -ceq 'vm-common-understanding-dev-bb19' -and
    $registryEndpoint -cmatch '^[a-z0-9]+\.azurecr\.io$'
if (-not $approvedTarget) {
    throw 'AZD outputs do not identify the approved milestone registry, VM, subscription, and resource group.'
}

$imageReference = "$registryEndpoint/schwartz-classifier:$ImageTag"
& az acr login --name $registryName --subscription $subscriptionId
if ($LASTEXITCODE -ne 0) {
    throw 'Could not authenticate to the milestone ACR for classifier image publication.'
}

& docker buildx build `
    --platform linux/arm64 `
    --push `
    --tag $imageReference `
    --file 'CommonUnderstanding.SchwartzClassifier\Dockerfile' `
    .
if ($LASTEXITCODE -ne 0) {
    throw 'The ARM64 Schwartz classifier image build or push failed.'
}

$remoteScript = @(
    'set -eu'
    'az login --identity --allow-no-subscriptions --output none'
    "az acr login --name $registryName"
    "docker pull '$imageReference'"
    'if docker container inspect schwartz-classifier >/dev/null 2>&1; then'
    '  docker rm -f schwartz-classifier'
    'fi'
    "docker run --detach --name schwartz-classifier --restart unless-stopped --publish 8080:8080 '$imageReference'"
    'for attempt in $(seq 1 30); do'
    '  if curl --fail --silent --max-time 5 http://127.0.0.1:8080/health; then'
    '    echo CLASSIFIER_HEALTH_OK'
    '    exit 0'
    '  fi'
    '  sleep 2'
    'done'
    'echo Classifier health check timed out after 60 seconds >&2'
    'exit 1'
) -join "`n"
$remoteScriptBase64 = [Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes($remoteScript))
$remoteScriptCommand = "echo $remoteScriptBase64 | base64 -d | bash"

$runCommandJson = & az vm run-command invoke `
    --subscription $subscriptionId `
    --resource-group $resourceGroup `
    --name $vmName `
    --command-id RunShellScript `
    --scripts $remoteScriptCommand `
    --output json
if ($LASTEXITCODE -ne 0) {
    throw 'Azure VM Run Command failed while installing the Schwartz classifier.'
}

$runCommand = $runCommandJson | ConvertFrom-Json
$runCommandOutput = @($runCommand.value | ForEach-Object {
    if (-not [string]::IsNullOrWhiteSpace($_.message)) {
        $_.message
    }
}) -join [Environment]::NewLine
if ($runCommandOutput -notmatch 'CLASSIFIER_HEALTH_OK') {
    throw "The classifier VM command did not report a successful container health check. Run Command output: $runCommandOutput"
}

Write-Output 'The ARM64 Schwartz classifier container is running and its VM-local health check passed.'
