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
$serverName = $env:SQL_SERVER
$databaseName = $env:SQL_DATABASE
$appName = $env:SERVICE_WEB_NAME
$clientIpText = $env:SQL_MIGRATION_CLIENT_IP
$dotnet = Join-Path $HOME '.dotnet\dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) {
    $dotnetCommand = Get-Command dotnet -CommandType Application -ErrorAction Stop
    $dotnet = $dotnetCommand.Source
}
$dotnetVersion = & $dotnet --version
if ($LASTEXITCODE -ne 0 -or $dotnetVersion -notmatch '^9\.') {
    throw 'The isolated SQL migration requires the .NET 9 SDK.'
}
$dotnetRoot = Split-Path -Parent $dotnet
$env:DOTNET_ROOT = $dotnetRoot
if (-not (($env:Path -split ';') -contains $dotnetRoot)) {
    $env:Path = "$dotnetRoot;$env:Path"
}

$approvedTarget = $resourceGroup -ceq 'rg-common-understanding-dev-bb19' -and
    $serverName -ceq 'sql-cu-central-7f31' -and
    $databaseName -ceq 'CommonUnderstanding' -and
    $appName -ceq 'app-common-understanding-dev-bb19'
if (-not $approvedTarget) {
    throw 'Refusing to grant SQL access outside the approved milestone resource group, server, database, or App Service.'
}

if ($subscriptionId -cne '3425f381-90e9-49d2-8a85-4c3cab0599ab') {
    throw 'Refusing to grant SQL access outside the approved Azure subscription.'
}
if ([string]::IsNullOrWhiteSpace($clientIpText)) {
    throw 'SQL_MIGRATION_CLIENT_IP is required.'
}
$clientIp = $null
if (-not [System.Net.IPAddress]::TryParse($clientIpText, [ref]$clientIp)) {
    throw 'SQL_MIGRATION_CLIENT_IP must be a valid IPv4 address.'
}
if ($clientIp.AddressFamily -ne [System.Net.Sockets.AddressFamily]::InterNetwork) {
    throw 'SQL_MIGRATION_CLIENT_IP must be an IPv4 address.'
}
$bytes = $clientIp.GetAddressBytes()
$isNonPublicAddress = $bytes[0] -in @(0, 10, 127, 169) -or ($bytes[0] -eq 172 -and $bytes[1] -ge 16 -and $bytes[1] -le 31) -or ($bytes[0] -eq 192 -and $bytes[1] -eq 168) -or ($bytes[0] -eq 100 -and $bytes[1] -ge 64 -and $bytes[1] -le 127) -or $bytes[0] -ge 224
if ($isNonPublicAddress) {
    throw 'SQL_MIGRATION_CLIENT_IP must be the deployment machine public IPv4 address.'
}

$sqlFile = Join-Path $PSScriptRoot '..\sql\grant-app-service-user.sql'
if (-not (Test-Path -LiteralPath $sqlFile)) {
    throw 'The guarded SQL grant script was not found.'
}
$sqlcmdCommand = Get-Command sqlcmd -CommandType Application -ErrorAction SilentlyContinue
$sqlcmdPath = if ($sqlcmdCommand) {
    $sqlcmdCommand.Source
} else {
    $wingetPackages = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Packages'
    $sqlcmdPackage = Get-ChildItem -Path $wingetPackages -Directory -Filter 'Microsoft.Sqlcmd_*' -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if ($sqlcmdPackage) {
        (Get-ChildItem -Path $sqlcmdPackage.FullName -Filter 'sqlcmd.exe' -File -Recurse -ErrorAction SilentlyContinue |
            Select-Object -First 1).FullName
    }
}
if (-not $sqlcmdPath -or -not (Test-Path -LiteralPath $sqlcmdPath)) {
    throw 'Modern sqlcmd is required to run the guarded SQL grant script.'
}
$sqlcmdHelp = & $sqlcmdPath -? 2>&1
if ($LASTEXITCODE -ne 0 -or ($sqlcmdHelp | Out-String) -notmatch 'ActiveDirectoryDefault') {
    throw 'sqlcmd must support ActiveDirectoryDefault authentication for the guarded SQL grant script.'
}

$firewallRuleName = 'azd-migration-' + [Guid]::NewGuid().ToString('N').Substring(0, 12)
$ruleCreated = $false
try {
    & az sql server firewall-rule create `
        --subscription $subscriptionId `
        --resource-group $resourceGroup `
        --server $serverName `
        --name $firewallRuleName `
        --start-ip-address $clientIpText `
        --end-ip-address $clientIpText `
        --output none
    if ($LASTEXITCODE -ne 0) {
        throw 'Failed to create the single-IP temporary SQL firewall rule.'
    }
    $ruleCreated = $true

    & $sqlcmdPath `
        -S "$serverName.database.windows.net" `
        -d $databaseName `
        --authentication-method ActiveDirectoryDefault `
        -x -b `
        -i $sqlFile
    if ($LASTEXITCODE -ne 0) {
        throw 'sqlcmd failed while granting the App Service managed identity database roles.'
    }

    $env:ASPNETCORE_ENVIRONMENT = 'Production'
    $env:DatabaseProvider = 'SqlServer'
    $env:ConnectionStrings__DefaultConnection = "Server=tcp:$serverName.database.windows.net,1433;Database=$databaseName;Encrypt=True;TrustServerCertificate=False;Authentication=Active Directory Default;Connection Timeout=30;"
    $toolDirectory = Join-Path $env:TEMP 'cu-dotnet-ef-9.0.3'
    $dotnetEf = Join-Path $toolDirectory 'dotnet-ef.exe'
    if (-not (Test-Path -LiteralPath $dotnetEf)) {
        New-Item -ItemType Directory -Path $toolDirectory -Force | Out-Null
        & $dotnet tool install --tool-path $toolDirectory dotnet-ef --version 9.0.3 --verbosity quiet
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $dotnetEf)) {
            throw 'Could not install the EF Core 9.0.3 command-line tool for the isolated database migration.'
        }
    }

    $repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
    Push-Location $repositoryRoot
    try {
        & $dotnetEf database update `
            --project 'CommonUnderstanding\CommonUnderstanding.csproj' `
            --startup-project 'CommonUnderstanding\CommonUnderstanding.csproj' `
            --no-build
        if ($LASTEXITCODE -ne 0) {
            throw 'EF Core migrations failed for the new CommonUnderstanding database.'
        }
    }
    finally {
        Pop-Location
    }

}
finally {
    if ($ruleCreated) {
        & az sql server firewall-rule delete `
            --subscription $subscriptionId `
            --resource-group $resourceGroup `
            --server $serverName `
            --name $firewallRuleName `
            --output none
        if ($LASTEXITCODE -ne 0) {
            throw 'Failed to remove the temporary SQL firewall rule; remove it manually before continuing.'
        }

        $remainingRule = & az sql server firewall-rule list `
            --subscription $subscriptionId `
            --resource-group $resourceGroup `
            --server $serverName `
            --query "[?name=='$firewallRuleName'].name" `
            --output tsv
        if ($LASTEXITCODE -ne 0 -or $remainingRule) {
            throw 'Could not verify removal of the temporary SQL firewall rule.'
        }
    }
}

Write-Output 'App Service SQL roles granted, isolated database migrations applied, and temporary firewall rule removal verified.'
