#!/usr/bin/env bash
set -euo pipefail

echo '==> Restore (high/critical NuGet audit failures are blocking)'
dotnet restore FanVerse.slnx
echo '==> Build'
dotnet build FanVerse.slnx --configuration Release --no-restore
echo '==> Test'
dotnet test FanVerse.slnx --configuration Release --no-build
echo '==> C# whitespace format'
dotnet format whitespace FanVerse.slnx --verify-no-changes --no-restore
echo '==> NuGet known vulnerabilities (direct + transitive)'
dotnet package list --project FanVerse.slnx --vulnerable --include-transitive --no-restore
echo '==> Git whitespace diff'
git diff --check
git diff --cached --check
echo 'Local .NET and whitespace checks complete. Secret scanning is a separate CI job; PostgreSQL integration tests require their own setup.'
