#!/usr/bin/env bash
# Optional Codex Cloud environment setup. Run from the repository root.
# Requires network access to official Microsoft .NET download endpoints and NuGet.
# Does NOT use Docker, .env, production secrets, or apply database migrations.
set -Eeuo pipefail

cd "$(dirname "$0")/.."
test -f FanVerse.slnx || { echo 'Missing FanVerse.slnx (run from backend checkout)' >&2; exit 2; }

# global.json permits later .NET 10 feature bands. Use an already compatible SDK where possible.
if command -v dotnet >/dev/null 2>&1 && dotnet --version | grep -Eq '^10\.'; then
  echo "Using existing .NET SDK: $(dotnet --version)"
else
  sdk_version='10.0.403'
  install_dir="$HOME/.dotnet"
  command -v curl >/dev/null 2>&1 || { echo 'curl is required to install .NET 10' >&2; exit 3; }
  installer="$(mktemp)"
  trap 'rm -f "$installer"' EXIT
  curl --fail --silent --show-error --location --retry 3 \
    https://dot.net/v1/dotnet-install.sh -o "$installer"
  # Official Microsoft installer, downloaded over HTTPS. Do not use third-party mirrors.
  bash "$installer" --version "$sdk_version" --install-dir "$install_dir" --no-path
  export DOTNET_ROOT="$install_dir"
  export PATH="$install_dir:$PATH"

  # Codex runs setup and agent tasks in separate shells. A setup-only export is NOT persistent.
  # Write to shell init files for later sessions; if using a custom shell, set DOTNET_ROOT/PATH
  # in the Codex environment settings as well.
  for profile in "$HOME/.bashrc" "$HOME/.profile"; do
    touch "$profile"
    if ! grep -Fq '# FanVerse Codex .NET SDK' "$profile"; then
      cat >> "$profile" <<'PROFILE'
# FanVerse Codex .NET SDK
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$DOTNET_ROOT:$PATH"
PROFILE
    fi
  done
  echo 'Installed .NET SDK and configured shell startup PATH.'
fi

printf 'SDK: '; dotnet --version
printf 'Tool manifest: '; test -f .config/dotnet-tools.json && echo found

dotnet tool restore
dotnet restore FanVerse.slnx
dotnet build FanVerse.slnx --configuration Release --no-restore
# The current model/migration metadata test does not need PostgreSQL; real DB tests need a separate integration gate.
dotnet test FanVerse.slnx --configuration Release --no-build
printf '%s\n' 'Codex Cloud setup complete (basic build/tests only; not a production validation).'
