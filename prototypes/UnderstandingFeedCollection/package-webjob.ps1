param([Parameter(Mandatory)][string]$Output)

$ErrorActionPreference = 'Stop'
$outputPath = [IO.Path]::GetFullPath($Output)
$jobFiles = @('hosted_cycle.py', 'collector.py', 'parse.py', 'luna.py', 'export_demo.py', 'analysis.py', 'digest.py', 'govuk_content.py', 'edition.py', 'review.py', 'briefs.py', 'discovery.py', 'editorial_review.py')
$env:CU_JOB_ROOT = $PSScriptRoot
$env:CU_JOB_OUTPUT = $outputPath
$env:CU_JOB_FILES = $jobFiles -join ';'
try {
    @'
import os
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

root = Path(os.environ['CU_JOB_ROOT'])
output = Path(os.environ['CU_JOB_OUTPUT'])
paths = [root / name for name in os.environ['CU_JOB_FILES'].split(';')]
paths.extend((root / 'webjob' / 'run.sh', root / 'webjob' / 'settings.job'))
with ZipFile(output, 'x', compression=ZIP_DEFLATED) as archive:
    for path in paths:
        info = ZipInfo(path.name)
        info.create_system = 3
        info.external_attr = (0o100755 if path.name == 'run.sh' else 0o100644) << 16
        archive.writestr(info, path.read_bytes().replace(b'\r\n', b'\n'), compress_type=ZIP_DEFLATED)
'@ | python -B -
    if ($LASTEXITCODE) { throw 'Could not package the collection WebJob.' }
    Get-FileHash -LiteralPath $outputPath
}
finally {
    Remove-Item Env:CU_JOB_ROOT, Env:CU_JOB_OUTPUT, Env:CU_JOB_FILES -ErrorAction SilentlyContinue
}
