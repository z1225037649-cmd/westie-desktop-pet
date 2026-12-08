[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Executable,
    [ValidateRange(1, 600)]
    [int]$TimeoutSeconds = 120
)

$ErrorActionPreference = 'Stop'
$application = Get-Item -LiteralPath $Executable
if ($application.PSIsContainer) { throw 'Self-test requires an executable file.' }
$resultLog = Join-Path $application.DirectoryName 'qa\results.txt'

# Inherit the native environment without rebuilding PowerShell's environment
# dictionary: Start-Process fails when inherited names differ only by case
# (for example NO_PROXY/no_proxy). Do not change the caller's environment.
$startInfo = New-Object System.Diagnostics.ProcessStartInfo
$startInfo.FileName = $application.FullName
$startInfo.Arguments = '--self-test'
$startInfo.WorkingDirectory = $application.DirectoryName
$startInfo.UseShellExecute = $false
$startInfo.CreateNoWindow = $true
$started = [DateTime]::UtcNow
$process = [System.Diagnostics.Process]::Start($startInfo)
try {
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        # This handle belongs only to the test process launched above.
        if (-not $process.HasExited) { $process.Kill() }
        [void]$process.WaitForExit(5000)
        throw "Application self-test timed out after $TimeoutSeconds seconds: $($application.FullName)"
    }
    $exitCode = $process.ExitCode
} finally {
    $process.Dispose()
}

if ($exitCode -ne 0) { throw "Application self-test failed (exit $exitCode): $($application.FullName)" }
if (-not (Test-Path -LiteralPath $resultLog -PathType Leaf) -or
    (Get-Item -LiteralPath $resultLog).LastWriteTimeUtc -lt $started) {
    throw "Application self-test did not produce a fresh result log: $resultLog"
}
$result = @(Get-Content -LiteralPath $resultLog -Encoding UTF8)
$result | Write-Output
if (-not ($result -match '^PASS:') -or ($result -match '^FAIL:')) {
    throw "Application self-test reported missing or failed checks: $resultLog"
}
Write-Output "PASS: application self-test exited successfully with a fresh result log: $($application.FullName)"
