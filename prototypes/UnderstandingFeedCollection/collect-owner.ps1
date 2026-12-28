param([Parameter(Mandatory)][string]$Python)

$ErrorActionPreference = 'Stop'
$work = Join-Path $env:LOCALAPPDATA 'CommonUnderstanding\WorldEvents'
New-Item -ItemType Directory -Path $work -Force | Out-Null
$log = Join-Path $work 'last-collection.log'
"Started $([DateTimeOffset]::UtcNow.ToString('O'))" | Set-Content -LiteralPath $log
$db = Join-Path $work 'live.sqlite'
$catalog = Join-Path $PSScriptRoot 'owner-seed.csv'
& $Python -B (Join-Path $PSScriptRoot 'collector.py') --once --live `
    --catalog $catalog --db $db *>> $log
$result = $LASTEXITCODE

$analysisConfig = Join-Path $work 'luna-settings.json'
if (Test-Path -LiteralPath $analysisConfig) {
    $settings = Get-Content -LiteralPath $analysisConfig -Raw | ConvertFrom-Json
    if ($settings.enabled -eq $true) {
        $argsForLuna = @('--db', $db, '--catalog', $catalog, '--endpoint', $settings.endpoint, '--deployment', $settings.deployment,
            '--input-rate', $settings.inputRate, '--output-rate', $settings.outputRate,
            '--input-token-ceiling', $settings.inputTokenCeiling, '--pricing-reference', $settings.pricingReference,
            '--permitted-revisions', (Join-Path $work 'luna-permissions.json'), '--confirm-verified-config')
        foreach ($source in $settings.sourceIds) { $argsForLuna += @('--allow-source', $source) }
        & $Python -B (Join-Path $PSScriptRoot 'luna.py') @argsForLuna *>> $log
        if ($LASTEXITCODE) { $result = $LASTEXITCODE }
    }
}

$reviews = Join-Path $work 'seed-reviews.json'
if ((Test-Path -LiteralPath $reviews) -and (Test-Path -LiteralPath $db)) {
    & $Python -B (Join-Path $PSScriptRoot 'export_demo.py') --db $db --catalog $catalog `
        --reviews $reviews --output (Join-Path $work 'latest-reviewed-edition.json') *>> $log
    if ($LASTEXITCODE) { $result = $LASTEXITCODE }
}
"Exited $result at $([DateTimeOffset]::UtcNow.ToString('O'))" | Add-Content -LiteralPath $log
exit $result
