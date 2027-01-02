# Pure policy checks only. Never execute ServiceSmoke or msiexec in this test.
$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path $PSScriptRoot) 'ci\ServiceGuard.ps1')
$allowed = @{
    OptIn=$true; RunnerTags='["saas-windows-medium-amd64"]'; Ci='true'
    Server='gitlab.com'; Project='example.invalid/lumapair'; Interactive=$false; Elevated=$true
}
Assert-LumaServiceHost @allowed
$invalid = @(
    @{Elevated=$false}, @{Interactive=$true}, @{OptIn=$false}, @{Ci='false'},
    @{Project='other/repo'}, @{Server='other.invalid'}, @{RunnerTags=''},
    @{RunnerTags='[]'}, @{RunnerTags='"saas-windows-medium-amd64"'},
    @{RunnerTags='["local-windows"]'}, @{RunnerTags='["saas-windows-medium-amd64",null]'},
    @{RunnerTags='["saas-windows-medium-amd64","Local-Windows"]'}
)
foreach ($case in $invalid) {
    $params = $allowed.Clone()
    foreach ($key in $case.Keys) { $params[$key]=$case[$key] }
    $blocked = $false
    try { Assert-LumaServiceHost @params } catch { $blocked=$true }
    if (!$blocked) { throw "Unsafe host accepted on condition $($case.Keys)." }
}
Write-Host "Service guard passed $($invalid.Count) rejection cases and one eligible host. No machine installation."
