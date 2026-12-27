# Run in a visible desktop PowerShell terminal; screenshot captures the real desktop.
$ErrorActionPreference = 'Stop'
$Host.UI.RawUI.WindowTitle = 'Bai6 dtc235200025'
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new()
$env:PYTHONIOENCODING = 'utf-8'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    python scripts/Verify-Resubmission.py
    if ($LASTEXITCODE -ne 0) { throw 'Bo thu chua hoan tat. Xem log va evidence/resubmission/results.json.' }
} finally { Pop-Location }
