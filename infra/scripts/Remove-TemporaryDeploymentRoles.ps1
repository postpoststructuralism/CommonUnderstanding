[CmdletBinding()]
param()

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
$deployerObjectId = $env:AZURE_PRINCIPAL_ID
$registryName = $env:AZURE_CONTAINER_REGISTRY_NAME
$appConfigurationName = $env:APP_CONFIGURATION_NAME

if ($subscriptionId -cne '3425f381-90e9-49d2-8a85-4c3cab0599ab' -or
    $resourceGroup -cne 'rg-common-understanding-dev-bb19' -or
    $registryName -cne 'crcommonunderstandingdevbb19' -or
    $appConfigurationName -cne 'appc-cumilestone-e2-7f31' -or
    [string]::IsNullOrWhiteSpace($deployerObjectId)) {
    throw 'Refusing to remove roles outside the approved milestone registry and App Configuration store.'
}

$roles = @(
    @{
        Name = 'ACR Push'
        Scope = "/subscriptions/$subscriptionId/resourceGroups/$resourceGroup/providers/Microsoft.ContainerRegistry/registries/$registryName"
        DefinitionId = '8311e382-0749-4cb8-b61a-304f252e45ec'
    },
    @{
        Name = 'App Configuration Data Owner'
        Scope = "/subscriptions/$subscriptionId/resourceGroups/$resourceGroup/providers/Microsoft.AppConfiguration/configurationStores/$appConfigurationName"
        DefinitionId = '5ae67dd6-50cb-40e7-96ff-dc2bfa4b606b'
    }
)

foreach ($role in $roles) {
    $assignmentsJson = & az role assignment list `
        --subscription $subscriptionId `
        --assignee $deployerObjectId `
        --scope $role.Scope `
        --output json
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to inspect the scoped $($role.Name) role assignment."
    }

    $assignments = @($assignmentsJson | ConvertFrom-Json | Where-Object {
        $_.principalId -eq $deployerObjectId -and
        $_.scope.TrimEnd('/') -ieq $role.Scope.TrimEnd('/') -and
        $_.roleDefinitionId.TrimEnd('/') -imatch "/$($role.DefinitionId)$"
    })

    foreach ($assignment in $assignments) {
        & az role assignment delete --subscription $subscriptionId --ids $assignment.id --output none
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to remove the scoped $($role.Name) role assignment."
        }
    }

    $remainingJson = & az role assignment list `
        --subscription $subscriptionId `
        --assignee $deployerObjectId `
        --scope $role.Scope `
        --output json
    if ($LASTEXITCODE -ne 0) {
        throw "Could not verify removal of the scoped $($role.Name) role assignment."
    }

    $remaining = @($remainingJson | ConvertFrom-Json | Where-Object {
        $_.principalId -eq $deployerObjectId -and
        $_.scope.TrimEnd('/') -ieq $role.Scope.TrimEnd('/') -and
        $_.roleDefinitionId.TrimEnd('/') -imatch "/$($role.DefinitionId)$"
    })
    if ($remaining.Count -gt 0) {
        throw "The scoped $($role.Name) role assignment remains after cleanup."
    }
}

Write-Output 'Temporary ACR Push and App Configuration Data Owner assignments are absent at their approved resource scopes.'
