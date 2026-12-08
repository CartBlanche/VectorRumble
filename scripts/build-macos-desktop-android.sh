#!/usr/bin/env bash
set -euo pipefail

# Release builds on a Mac: Windows, Linux and universal macOS with MonoPack (and a macOS .pkg, which can be signed
# and notarised), a signed Android APK/AAB, and the editor's zip. Outputs go to ./artifacts/<name>.<build_number>/
# VectorEngine must sit next to this repository (or set EngineDir).

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
CONFIGURATION="${CONFIGURATION:-Release}"
BUILD_NUMBER="${BUILD_NUMBER:-$(date +%Y%m%d%H%M%S)}"
ARTIFACTS_ROOT="${ROOT_DIR}/artifacts"

DESKTOP_PROJECT="${ROOT_DIR}/Desktop/VectorRumble.csproj"
DESKTOP_RIDS="${DESKTOP_RIDS:-win-x64,win-arm64,linux-x64,linux-arm64,osx-x64,osx-arm64}"
INFO_PLIST="${ROOT_DIR}/Info.plist"
ICNS_FILE="${ROOT_DIR}/VectorRumble.icns"
PKG_IDENTIFIER="${PKG_IDENTIFIER:-com.softsavage.vectorrumble}"
PKG_VERSION="${PKG_VERSION:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "${ROOT_DIR}/Directory.Build.props")}"

# Signing, notarising and the installer are in package-macos-pkg.sh (its header lists the overrides it reads).
PKG_SCRIPT="${ROOT_DIR}/scripts/package-macos-pkg.sh"
export ENTITLEMENTS="${ENTITLEMENTS:-${ROOT_DIR}/Entitlements.plist}"
export BUNDLE_NAME="${BUNDLE_NAME:-Vector Rumble}"
ITCH_MANIFEST="${ROOT_DIR}/.itch.toml"
export ITCH_MANIFEST

# Android release signing. The keystore lives outside the repository and its password is never stored: it is read
# from VR_KEYSTORE_PASSWORD, or asked for when the script runs.
ANDROID_PROJECT="${ROOT_DIR}/Android/VectorRumble.csproj"
ANDROID_FRAMEWORK="${ANDROID_FRAMEWORK:-net10.0-android}"
ANDROID_KEYSTORE="${ANDROID_KEYSTORE:-${HOME}/.keys/vectorrumble.keystore}"
ANDROID_KEY_ALIAS="${ANDROID_KEY_ALIAS:-vectorrumble}"

SKIP_DESKTOP=0
SKIP_ANDROID=0
SKIP_EDITOR=0
SIGN_ARGS=()
ANDROID_DEBUG_SIGN=0

usage() {
  cat <<'USAGE'
Usage: scripts/build-macos-desktop-android.sh [options]

Options:
  --build-number <value>   Suffix of the artifact folders. Default: date and time.
  --sign                   Sign the macOS .app (Developer ID Application, hardened runtime) and the .pkg
                           (Developer ID Installer).
  --notarize               As --sign, then send the .pkg to Apple, wait, and staple the ticket.
  --skip-desktop           No Windows, Linux or macOS builds.
  --skip-android           No Android build.
  --skip-editor            No editor tests or zip.
  --debug-sign             Sign Android with the debug key (testing only, not for release).
  --help                   Show this text.

Environment overrides:
  BUILD_NUMBER, CONFIGURATION, DESKTOP_RIDS, PKG_IDENTIFIER, PKG_VERSION, ENTITLEMENTS, BUNDLE_NAME
  SIGN_APP_IDENTITY, SIGN_PKG_IDENTITY, NOTARY_PROFILE (default: savage-notary)
  ANDROID_KEYSTORE (default ~/.keys/vectorrumble.keystore), ANDROID_KEY_ALIAS (default vectorrumble)
  VR_KEYSTORE_PASSWORD (asked for if not set)
USAGE
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --build-number) BUILD_NUMBER="$2"; shift 2 ;;
    --sign) SIGN_ARGS=(--sign); shift ;;
    --notarize) SIGN_ARGS=(--notarize); shift ;;
    --skip-desktop) SKIP_DESKTOP=1; shift ;;
    --skip-android) SKIP_ANDROID=1; shift ;;
    --skip-editor) SKIP_EDITOR=1; shift ;;
    --debug-sign) ANDROID_DEBUG_SIGN=1; shift ;;
    --help|-h) usage; exit 0 ;;
    *) echo "Unknown argument: $1" >&2; usage; exit 1 ;;
  esac
done

DESKTOP_OUT_DIR="${ARTIFACTS_ROOT}/VectorRumble.${BUILD_NUMBER}"
ANDROID_OUT_DIR="${ARTIFACTS_ROOT}/Android.${BUILD_NUMBER}"
# no build number, so each release uploads to itch under the same name, like the Windows and Linux archives
export ITCH_ZIP="${DESKTOP_OUT_DIR}/VectorRumble-macos-itch.zip"
EDITOR_DIR="${ROOT_DIR}/Editor"
EDITOR_OUT_DIR="${ARTIFACTS_ROOT}/Editor.${BUILD_NUMBER}"

log() { printf '\n[%s] %s\n' "$(date +%H:%M:%S)" "$*"; }
fail() { echo "$*" >&2; exit 1; }
require_cmd() { command -v "$1" >/dev/null 2>&1 || fail "Required command not found: $1"; }

# The checks run before any building, so a missing key or a wrong password fails straight away.
prepare_android_signing() {
  [[ "${ANDROID_DEBUG_SIGN}" -eq 0 ]] || return 0
  require_cmd keytool
  [[ -f "${ANDROID_KEYSTORE}" ]] || fail "Android keystore not found: ${ANDROID_KEYSTORE}
Set ANDROID_KEYSTORE, or pass --debug-sign for a test build."
  if [[ -z "${VR_KEYSTORE_PASSWORD:-}" ]]; then
    [[ -t 0 ]] || fail "Set VR_KEYSTORE_PASSWORD, or run this in a terminal to be asked for it."
    read -r -s -p "Keystore password: " VR_KEYSTORE_PASSWORD
    echo
  fi
  export VR_KEYSTORE_PASSWORD
  keytool -list -keystore "${ANDROID_KEYSTORE}" -alias "${ANDROID_KEY_ALIAS}" -storepass:env VR_KEYSTORE_PASSWORD >/dev/null 2>&1 ||
    fail "Wrong password, or no key called '${ANDROID_KEY_ALIAS}' in ${ANDROID_KEYSTORE}. To add that key:
  keytool -genkeypair -v -keystore \"${ANDROID_KEYSTORE}\" -alias ${ANDROID_KEY_ALIAS} -keyalg RSA -keysize 4096 -validity 10000"
}

package_desktop() {
  mkdir -p "${DESKTOP_OUT_DIR}"
  log "Packaging the desktop builds (${DESKTOP_RIDS})"
  (cd "${ROOT_DIR}" && dotnet tool restore && dotnet monopack -p "${DESKTOP_PROJECT}" -o "${DESKTOP_OUT_DIR}" \
    -rids "${DESKTOP_RIDS}" --macos-universal -i "${INFO_PLIST}" -c "${ICNS_FILE}" -v \
    --publish-args "-p:Configuration=${CONFIGURATION} -p:PublishSingleFile=true")
  "${ROOT_DIR}/scripts/add-itch-manifest.sh" "${DESKTOP_OUT_DIR}" "${ITCH_MANIFEST}"
  "${PKG_SCRIPT}" "${DESKTOP_OUT_DIR}" "${DESKTOP_OUT_DIR}/VectorRumble-macos-${BUILD_NUMBER}.pkg" \
    "${PKG_IDENTIFIER}" "${PKG_VERSION}" ${SIGN_ARGS[@]+"${SIGN_ARGS[@]}"}
}

publish_android() {
  local signing_args
  mkdir -p "${ANDROID_OUT_DIR}"
  if [[ "${ANDROID_DEBUG_SIGN}" -eq 1 ]]; then
    log "Signing Android with the DEBUG key: do not release this build"
    signing_args=(-p:AndroidKeyStore=False)
  else
    log "Signing Android with ${ANDROID_KEYSTORE} (alias ${ANDROID_KEY_ALIAS})"
    # "env:" makes the build read the password from the environment, keeping it off the command line and out of logs
    signing_args=(
      -p:AndroidKeyStore=True
      -p:AndroidSigningKeyStore="${ANDROID_KEYSTORE}"
      -p:AndroidSigningKeyAlias="${ANDROID_KEY_ALIAS}"
      -p:AndroidSigningStorePass=env:VR_KEYSTORE_PASSWORD
      -p:AndroidSigningKeyPass=env:VR_KEYSTORE_PASSWORD
    )
  fi
  dotnet publish "${ANDROID_PROJECT}" -c "${CONFIGURATION}" -f "${ANDROID_FRAMEWORK}" -o "${ANDROID_OUT_DIR}" "${signing_args[@]}"
  # the signed APK is stamped 1981 (reproducible zip), so give it the build time
  find "${ANDROID_OUT_DIR}" \( -name "*.apk" -o -name "*.aab" \) -exec touch {} +
}

# The editor's tests run before anything is built, so a failure stops the script early.
test_editor() {
  require_cmd node
  log "Testing the editor"
  (cd "${EDITOR_DIR}" && node tests/run.mjs)
}

package_editor() {
  local version zip
  mkdir -p "${EDITOR_OUT_DIR}"
  log "Packaging the editor"
  (cd "${EDITOR_DIR}" && node tools/make-zip.mjs)
  version="$(cd "${EDITOR_DIR}" && node -p 'require("./package.json").version')"
  zip="vector-rumble-editor-${version}.zip"
  # a plain copy, so the file is stamped with the time of this build
  cp "${EDITOR_DIR}/dist/${zip}" "${EDITOR_OUT_DIR}/${zip}"
}

for cmd in dotnet find mktemp; do require_cmd "${cmd}"; done
if [[ "${SKIP_DESKTOP}" -eq 0 && ${#SIGN_ARGS[@]} -gt 0 ]]; then
  "${PKG_SCRIPT}" "${SIGN_ARGS[@]}" --check
fi
[[ "${SKIP_ANDROID}" -eq 1 ]] || prepare_android_signing
[[ "${SKIP_EDITOR}" -eq 1 ]] || test_editor

[[ "${SKIP_DESKTOP}" -eq 1 ]] || package_desktop
[[ "${SKIP_ANDROID}" -eq 1 ]] || publish_android
[[ "${SKIP_EDITOR}" -eq 1 ]] || package_editor

log "Done: ${ARTIFACTS_ROOT}"
find "${ARTIFACTS_ROOT}" -maxdepth 2 -type f \( -name "*.zip" -o -name "*.tar.gz" -o -name "*.pkg" -o -name "*.apk" -o -name "*.aab" \) -path "*${BUILD_NUMBER}*" | sort
