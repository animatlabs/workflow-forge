# Runs net48 xUnit v3 test executables (SDK 10 + global.json MTP cannot drive net48 via "dotnet test -f net48").
$ErrorActionPreference = 'Stop'
$repoRoot = Resolve-Path (Join-Path $PSScriptRoot '..')
# Recurses because projects that pin a RuntimeIdentifier for net48 (needed so NuGet selects the
# matching native asset, e.g. e_sqlite3.dll) build to bin\Release\net48\<rid>\.
$searchRoot = Join-Path $repoRoot 'tests\*\bin\Release\net48'
$exes = Get-ChildItem -Path $searchRoot -Recurse -Filter '*Tests.exe' -ErrorAction SilentlyContinue | Sort-Object FullName
if ($exes.Count -eq 0) {
    Write-Error "No net48 test executables under tests\*\bin\Release\net48. Run: dotnet build WorkflowForge.sln -c Release"
}
$failures = 0
foreach ($exe in $exes) {
    Write-Host "=== $($exe.FullName) ==="
    & $exe.FullName
    if ($LASTEXITCODE -ne 0) {
        $failures++
    }
}
if ($failures -gt 0) {
    Write-Error "$failures net48 test project(s) failed."
}
Write-Host "All $($exes.Count) net48 test executables passed."