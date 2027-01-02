# Keep the decision independent of the installer so negative paths can run
# on a persistent worker without starting any machine operations.
function Assert-LumaServiceHost([bool]$OptIn, [string]$RunnerTags, [string]$Ci,
    [string]$Server, [string]$Project, [bool]$Interactive, [bool]$Elevated) {
    if (!$OptIn -or $RunnerTags.Trim() -notmatch '^\[.*\]$') {
        throw 'Machine installation requires an explicitly selected disposable Windows runner.'
    }
    $tags = ConvertFrom-Json -InputObject $RunnerTags -ErrorAction Stop
    foreach ($tag in $tags) {
        if ($tag -isnot [string] -or !$tag.Trim()) { throw 'Invalid runner tags.' }
    }
    if ($tags -contains 'local-windows' -or $tags -notcontains 'saas-windows-medium-amd64') {
        throw 'Machine installation is disabled on persistent runners.'
    }
    if ($Ci -ne 'true' -or $Server -ne 'gitlab.com' -or
        $Project -ine 'example.invalid/lumapair' -or $Interactive) {
        throw 'This check requires the noninteractive GitLab Windows job.'
    }
    if (!$Elevated) {
        throw 'Service installation was requested but the disposable runner is not elevated.'
    }
}
