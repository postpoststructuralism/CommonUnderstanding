[CmdletBinding()]
param(
    [string]$SubscriptionId = '3425f381-90e9-49d2-8a85-4c3cab0599ab',
    [string[]]$ResourceGroupName = @('rg-common-understanding-dev-bb19', 'CommonUnderstanding'),
    [datetime]$EndDateUtc = [datetime]::UtcNow.Date,
    [ValidateRange(1, 3650)]
    [int]$Days = 60,
    [ValidateRange(0.01, 1000)]
    [decimal]$FloorUsd = 1.00,
    [ValidateRange(0.01, 1000)]
    [decimal]$BillingCurrencyPerUsd = 1.431493,
    [string]$ExportCsvPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$env:AZURE_EXTENSION_DIR = Join-Path $env:TEMP 'cu-az-empty-extensions'

$workloads = @(
    'app-service',
    'azure-sql-database',
    'ai-search',
    'schwartz-classifier',
    'container-registry',
    'azure-front-door',
    'api-management',
    'app-configuration'
)

$to = $EndDateUtc.Date
$from = $to.AddDays(-$Days)
$request = @{
    type = 'Usage'
    timeframe = 'Custom'
    timePeriod = @{
        from = $from.ToString('yyyy-MM-ddT00:00:00Z')
        to = $to.ToString('yyyy-MM-ddT00:00:00Z')
    }
    dataset = @{
        granularity = 'Daily'
        aggregation = @{
            totalCost = @{
                name = 'PreTaxCost'
                function = 'Sum'
            }
        }
        grouping = @(
            @{
                type = 'TagKey'
                name = 'workload'
            },
            @{
                type = 'Dimension'
                name = 'ResourceId'
            }
        )
    }
}

$requestJson = ConvertTo-Json -InputObject $request -Depth 10 -Compress
$accessToken = az account get-access-token --subscription $SubscriptionId --resource https://management.azure.com --query accessToken --output tsv
if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($accessToken)) {
    throw 'Could not acquire an Azure Resource Manager token. Check Azure CLI sign-in.'
}

$headers = @{ Authorization = "Bearer $accessToken" }
$dailyCosts = @{}
$billingCurrency = $null
foreach ($group in ($ResourceGroupName | Select-Object -Unique)) {
$scope = "/subscriptions/$SubscriptionId/resourceGroups/$([Uri]::EscapeDataString($group))"
$uri = "https://management.azure.com$scope/providers/Microsoft.CostManagement/query?api-version=2023-11-01"
do {
$response = $null
$maxAttempts = 3
for ($attempt = 1; $attempt -le $maxAttempts; $attempt++) {
    try {
        $response = Invoke-RestMethod -Method Post -Uri $uri -Headers $headers -ContentType 'application/json' -Body $requestJson -ErrorAction Stop
        break
    }
    catch {
        $httpResponse = $_.Exception.Response
        $statusCode = if ($null -ne $httpResponse) { [int]$httpResponse.StatusCode } else { 0 }
        if ($statusCode -notin @(429, 503) -or $attempt -eq $maxAttempts) {
            if ($_.ErrorDetails.Message) {
                throw "Azure Cost Management query failed with HTTP $statusCode`: $($_.ErrorDetails.Message)"
            }

            throw
        }

        $delaySeconds = 5 * $attempt
        if ($null -ne $httpResponse.Headers.RetryAfter) {
            if ($null -ne $httpResponse.Headers.RetryAfter.Delta) {
                $delaySeconds = [Math]::Ceiling($httpResponse.Headers.RetryAfter.Delta.TotalSeconds)
            }
            elseif ($null -ne $httpResponse.Headers.RetryAfter.Date) {
                $delaySeconds = [Math]::Ceiling(($httpResponse.Headers.RetryAfter.Date - [datetimeoffset]::UtcNow).TotalSeconds)
            }
        }
        elseif ($httpResponse.Headers.Contains('x-ms-ratelimit-microsoft.consumption-retry-after')) {
            $retryAfter = [string]($httpResponse.Headers.GetValues('x-ms-ratelimit-microsoft.consumption-retry-after') | Select-Object -First 1)
            $parsedDelay = 0
            if ([int]::TryParse($retryAfter, [ref]$parsedDelay)) {
                $delaySeconds = $parsedDelay
            }
        }

        $delaySeconds = [Math]::Min(120, [Math]::Max(1, $delaySeconds))
        Write-Warning "Cost Management throttled the query (HTTP $statusCode); retrying in $delaySeconds seconds."
        Start-Sleep -Seconds $delaySeconds
    }
}

if ($null -eq $response) { break }
$columns = @($response.properties.columns | ForEach-Object { $_.name })
$rows = @($response.properties.rows)
$costIndex = [Array]::IndexOf($columns, 'PreTaxCost')
$dateIndex = [Array]::IndexOf($columns, 'UsageDate')
$currencyIndex = [Array]::IndexOf($columns, 'Currency')
$resourceIdIndex = [Array]::IndexOf($columns, 'ResourceId')
$workloadIndex = -1
for ($index = 0; $index -lt $columns.Count; $index++) {
    if ($columns[$index] -eq 'workload' -or $columns[$index] -eq 'TagValue') {
        $workloadIndex = $index
        break
    }
}

if ($workloadIndex -lt 0 -and $rows.Count -gt 0) {
    for ($index = 0; $index -lt $columns.Count; $index++) {
        if ($index -eq $costIndex -or $index -eq $dateIndex -or $index -eq $currencyIndex) {
            continue
        }

        $columnValues = @($rows | ForEach-Object { [string]$_[$index] })
        if (@($workloads | Where-Object { $columnValues -contains $_ }).Count -gt 0) {
            $workloadIndex = $index
            break
        }
    }
}

if ($costIndex -lt 0 -or $dateIndex -lt 0 -or $currencyIndex -lt 0 -or $resourceIdIndex -lt 0) {
    throw "Cost Management response did not contain the expected cost, date, currency, and resource ID columns. Returned columns: $($columns -join ', ')."
}

foreach ($row in $rows) {
    $workload = if ($workloadIndex -ge 0) { [string]$row[$workloadIndex] } else { '' }
    $resourceId = [string]$row[$resourceIdIndex]
    if ($resourceId -match '/Microsoft.Web/serverfarms/asp-common-understanding-dev-bb19$' -and $ResourceGroupName -contains 'CommonUnderstanding') {
        continue
    }
    if ($resourceId -match '/resourceGroups/CommonUnderstanding/providers/Microsoft.Web/serverfarms/common-understanding-v2-plan$') {
        $workload = 'app-service'
    }
    if ($resourceId -match '/resourceGroups/CommonUnderstanding/providers/Microsoft.Sql/servers/cu-sql-zhpcjg/databases/CommonUnderstanding$') {
        $workload = 'azure-sql-database'
    }
    if ($resourceId -match '/resourceGroups/rg-common-understanding-dev-bb19/providers/Microsoft.Sql/servers/sql-cu-central-7f31/databases/CommonUnderstanding$' -and $ResourceGroupName -contains 'CommonUnderstanding') {
        continue
    }
    if ($workloads -notcontains $workload -and $resourceId -match '/disks/vm-common-understanding-dev-bb19-osdisk$') {
        $workload = 'schwartz-classifier'
    }
    if ($workloads -notcontains $workload) {
        continue
    }

    $dateValue = [string]$row[$dateIndex]
    $date = [datetime]::ParseExact($dateValue, 'yyyyMMdd', [Globalization.CultureInfo]::InvariantCulture).Date
    if ($date -lt $from -or $date -ge $to) {
        continue
    }

    $rowCurrency = [string]$row[$currencyIndex]
    if ($billingCurrency -and $billingCurrency -ne $rowCurrency) {
        throw "Cannot combine Cost Management results in $billingCurrency and $rowCurrency."
    }
    $billingCurrency = $rowCurrency
    $key = '{0}|{1}' -f $workload, $date.ToString('yyyy-MM-dd')
    $cost = [decimal]$row[$costIndex]
    if ($dailyCosts.ContainsKey($key)) {
        $dailyCosts[$key] += $cost
    }
    else {
        $dailyCosts[$key] = $cost
    }
}
$nextLink = $response.properties.PSObject.Properties['nextLink']
$uri = if ($nextLink) { $nextLink.Value } else { $null }
if ($uri -and (([uri]$uri).Host -ne 'management.azure.com' -or ([uri]$uri).Scheme -ne 'https')) {
    throw 'Unexpected Cost Management pagination host.'
}
} while ($uri)
}

if (-not $billingCurrency) {
    $billingCurrency = 'CAD'
}

$dailyRecords = @()
foreach ($workload in $workloads) {
    for ($date = $from; $date -lt $to; $date = $date.AddDays(1)) {
        $key = '{0}|{1}' -f $workload, $date.ToString('yyyy-MM-dd')
        $localCost = [decimal]0
        if ($dailyCosts.ContainsKey($key)) {
            $localCost = $dailyCosts[$key]
        }

        $dailyRecords += [pscustomobject]@{
            Date = $date.ToString('yyyy-MM-dd')
            Workload = $workload
            DailyCost = [math]::Round($localCost, 4)
            Currency = $billingCurrency
            ApproxUsd = [math]::Round(($localCost / $BillingCurrencyPerUsd), 4)
        }
    }
}

$thresholdInBillingCurrency = $FloorUsd * $BillingCurrencyPerUsd
$summary = foreach ($workload in $workloads) {
    $streak = 0
    for ($date = $to.AddDays(-1); $date -ge $from; $date = $date.AddDays(-1)) {
        $key = '{0}|{1}' -f $workload, $date.ToString('yyyy-MM-dd')
        $cost = [decimal]0
        if ($dailyCosts.ContainsKey($key)) {
            $cost = $dailyCosts[$key]
        }

        if ($cost -gt $thresholdInBillingCurrency) {
            $streak++
        }
        else {
            break
        }
    }

    [pscustomobject]@{
        Workload = $workload
        CurrentConsecutiveDaysAboveFloor = $streak
        FloorUsd = $FloorUsd
        ApproxFloorInBillingCurrency = [math]::Round($thresholdInBillingCurrency, 4)
        Currency = $billingCurrency
    }
}

if ($ExportCsvPath) {
    $dailyRecords | Export-Csv -LiteralPath $ExportCsvPath -NoTypeInformation -Encoding UTF8
    Write-Host "Daily detail exported to $ExportCsvPath"
}

Write-Host "Daily costs ($($from.ToString('yyyy-MM-dd')) through $($to.AddDays(-1).ToString('yyyy-MM-dd'))) in $billingCurrency; approximate USD uses $BillingCurrencyPerUsd $billingCurrency/USD."
$dailyRecords | Format-Table -AutoSize
Write-Host "Current streaks above $FloorUsd USD/day"
$summary | Format-Table -AutoSize
