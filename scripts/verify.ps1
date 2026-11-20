$ErrorActionPreference = 'Stop'

function Invoke-Checked([string]$Description, [string[]]$Command) {
    Write-Host "==> $Description"
    $executable = $Command[0]
    $arguments = $Command[1..($Command.Length - 1)]
    & $executable @arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$Description failed with exit code $LASTEXITCODE"
    }
}

Invoke-Checked 'Restore (NuGet audit)' @('dotnet', 'restore', 'FanVerse.slnx')
Invoke-Checked 'Build' @('dotnet', 'build', 'FanVerse.slnx', '--configuration', 'Release', '--no-restore')
Invoke-Checked 'Test' @('dotnet', 'test', 'FanVerse.slnx', '--configuration', 'Release', '--no-build')
Invoke-Checked 'C# whitespace format' @('dotnet', 'format', 'whitespace', 'FanVerse.slnx', '--verify-no-changes', '--no-restore')
Invoke-Checked 'NuGet vulnerabilities' @('dotnet', 'package', 'list', '--project', 'FanVerse.slnx', '--vulnerable', '--include-transitive', '--no-restore')
Invoke-Checked 'Git diff whitespace' @('git', 'diff', '--check')
Invoke-Checked 'Git staged diff whitespace' @('git', 'diff', '--cached', '--check')
Write-Host 'Local checks complete. CI separately scans secrets; DB integration still requires isolated Postgres.'
