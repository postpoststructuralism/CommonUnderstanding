param([switch]$Apply)

$ErrorActionPreference = 'Stop'
$work = Join-Path $env:LOCALAPPDATA 'CommonUnderstanding\WorldEvents'
$edition = Join-Path $work 'edition-to-publish.json'
python -B (Join-Path $PSScriptRoot 'export_demo.py') `
    --db (Join-Path $work 'live.sqlite') --catalog (Join-Path $PSScriptRoot 'owner-seed.csv') `
    --reviews (Join-Path $work 'seed-reviews.json') --output $edition
if ($LASTEXITCODE) { throw 'Edition export failed; nothing was uploaded.' }
$cards = (Get-Content -LiteralPath $edition -Raw | ConvertFrom-Json).events
if ((Get-Item -LiteralPath $edition).Length -gt 1MB) { throw 'Edition exceeds the application snapshot limit.' }
Write-Output "Edition: $($cards.Count) reviewed cards."
if (!$Apply) { return }

az webapp deploy --subscription 3425f381-90e9-49d2-8a85-4c3cab0599ab `
    -g CommonUnderstanding -n common-understanding-v2 --src-path $edition --type static `
    --target-path /home/data/world-events-seed.json --restart false --track-status false --query status -o tsv
if ($LASTEXITCODE) { throw 'Azure did not confirm the edition upload.' }
