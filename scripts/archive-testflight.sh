#!/usr/bin/env bash
# Run on a Mac with the project's distribution identity and App Store profile installed.
set -euo pipefail

if [[ $# != 1 || ! $1 =~ ^[1-9][0-9]*$ ]]; then
  echo "Uso: bash scripts/archive-testflight.sh NUMERO_DE_BUILD" >&2
  exit 2
fi
[[ $(uname -s) == Darwin ]] || { echo "Se necesita macOS con Xcode." >&2; exit 1; }
cd "$(dirname "$0")/.."
build=$1
mobile=src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj
out="$PWD/artifacts/testflight/$build"
mkdir -p "$out"
dest="$out/YUKU-1.0-$build.ipa"
[[ ! -e $dest ]] || { echo "Ya existe $dest. Revisá el número de build." >&2; exit 1; }
# Never pick an old IPA from bin/ or reuse the normal StoreKit build.
work=$(mktemp -d "$out/archive.XXXXXXXX")
trap '[[ $work == "$out"/archive.???????? ]] && rm -rf -- "$work"' EXIT
profile="-p:TravelCompanionTestFlightBuild=$build"
publish_args=("-p:PublishDir=$work/publish/")
if [[ -n ${IOS_PROFILE_UUID:-} ]]; then
  [[ $IOS_PROFILE_UUID =~ ^[0-9A-Fa-f-]{36}$ ]] || { echo "UUID de perfil inválido." >&2; exit 1; }
  publish_args+=("-p:CodesignProvision=$IOS_PROFILE_UUID")
fi
dotnet restore "$mobile" --no-dependencies -p:TargetFramework=net10.0-ios -r ios-arm64 \
  -p:Configuration=Release "$profile" --artifacts-path "$work/obj-bin" --verbosity minimal
dotnet restore src/TravelCompanion.Shared/TravelCompanion.Shared.csproj \
  --artifacts-path "$work/obj-bin" --verbosity minimal
dotnet publish "$mobile" -c Release -f net10.0-ios -r ios-arm64 --no-restore \
  "$profile" -p:ArchiveOnBuild=true -p:BuildIpa=true --artifacts-path "$work/obj-bin" \
  "${publish_args[@]}" --verbosity minimal

shopt -s nullglob
ipas=("$work"/publish/*.ipa)
[[ ${#ipas[@]} == 1 ]] || { echo "Se esperaba una única IPA nueva." >&2; exit 1; }
ditto -x -k "${ipas[0]}" "$work/check"
apps=("$work"/check/Payload/*.app)
[[ ${#apps[@]} == 1 ]] || { echo "Payload inesperado." >&2; exit 1; }
app=${apps[0]}
codesign --verify --deep --strict "$app"
read_plist() { /usr/libexec/PlistBuddy -c "Print :$2" "$1"; }
check_value() {
  local actual
  actual=$(read_plist "$1" "$2")
  [[ $actual == "$3" ]] || { echo "Valor inesperado en $2." >&2; exit 1; }
}
check_value "$app/Info.plist" CFBundleIdentifier com.yuku.travelcompanion.app
check_value "$app/Info.plist" CFBundleShortVersionString 1.0
check_value "$app/Info.plist" CFBundleVersion "$build"
check_value "$app/Info.plist" DTPlatformName iphoneos
security cms -D -i "$app/embedded.mobileprovision" > "$work/profile.plist"
check_value "$work/profile.plist" Entitlements:beta-reports-active true
check_value "$work/profile.plist" Entitlements:get-task-allow false
mv "${ipas[0]}" "$dest"
shasum -a 256 "$dest"
