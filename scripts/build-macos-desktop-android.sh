#!/usr/bin/env bash
set -euo pipefail

# Release builds on a Mac: Windows, Linux and universal macOS with MonoPack (and a macOS .pkg, which can be signed
# and notarised), and a signed Android APK/AAB. Outputs go to ./artifacts/<name>.<build_number>/
# VectorEngine must sit next to this repository (or set EngineDir).

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
CONFIGURATION="${CONFIGURATION:-Release}"
BUILD_NUMBER="${BUILD_NUMBER:-$(date +%Y%m%d%H%M%S)}"
ARTIFACTS_ROOT="${ROOT_DIR}/artifacts"

DESKTOP_PROJECT="${ROOT_DIR}/Desktop/VectorRumble.csproj"
DESKTOP_RIDS="${DESKTOP_RIDS:-win-x64,win-arm64,linux-x64,linux-arm64,osx-x64,osx-arm64}"
INFO_PLIST="${ROOT_DIR}/Info.plist"
ICNS_FILE="${ROOT_DIR}/VectorRumble.icns"
ENTITLEMENTS="${ENTITLEMENTS:-${ROOT_DIR}/Entitlements.plist}"
PKG_IDENTIFIER="${PKG_IDENTIFIER:-com.softsavage.vectorrumble}"
PKG_VERSION="${PKG_VERSION:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "${ROOT_DIR}/Directory.Build.props")}"

# Signing and notarisation. Identities are found in the keychain unless set.
SIGN_APP_IDENTITY="${SIGN_APP_IDENTITY:-}"
SIGN_PKG_IDENTITY="${SIGN_PKG_IDENTITY:-}"
NOTARY_PROFILE="${NOTARY_PROFILE:-savage-notary}"

# Android release signing. The keystore lives outside the repository and its password is never stored: it is read
# from VR_KEYSTORE_PASSWORD, or asked for when the script runs.
ANDROID_PROJECT="${ROOT_DIR}/Android/VectorRumble.csproj"
ANDROID_FRAMEWORK="${ANDROID_FRAMEWORK:-net10.0-android}"
ANDROID_KEYSTORE="${ANDROID_KEYSTORE:-${HOME}/.keys/vectorrumble.keystore}"
ANDROID_KEY_ALIAS="${ANDROID_KEY_ALIAS:-vectorrumble}"

SKIP_DESKTOP=0
SKIP_ANDROID=0
SIGN=0
NOTARIZE=0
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
  --debug-sign             Sign Android with the debug key (testing only, not for release).
  --help                   Show this text.

Environment overrides:
  BUILD_NUMBER, CONFIGURATION, DESKTOP_RIDS, PKG_IDENTIFIER, PKG_VERSION, ENTITLEMENTS
  SIGN_APP_IDENTITY, SIGN_PKG_IDENTITY, NOTARY_PROFILE (default: savage-notary)
  ANDROID_KEYSTORE (default ~/.keys/vectorrumble.keystore), ANDROID_KEY_ALIAS (default vectorrumble)
  VR_KEYSTORE_PASSWORD (asked for if not set)
USAGE
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --build-number) BUILD_NUMBER="$2"; shift 2 ;;
    --sign) SIGN=1; shift ;;
    --notarize) SIGN=1; NOTARIZE=1; shift ;;
    --skip-desktop) SKIP_DESKTOP=1; shift ;;
    --skip-android) SKIP_ANDROID=1; shift ;;
    --debug-sign) ANDROID_DEBUG_SIGN=1; shift ;;
    --help|-h) usage; exit 0 ;;
    *) echo "Unknown argument: $1" >&2; usage; exit 1 ;;
  esac
done

DESKTOP_OUT_DIR="${ARTIFACTS_ROOT}/VectorRumble.${BUILD_NUMBER}"
ANDROID_OUT_DIR="${ARTIFACTS_ROOT}/Android.${BUILD_NUMBER}"
TEMP_DIR=""
STAGE_DIR=""
cleanup() {
  [[ -z "${TEMP_DIR}" ]] || rm -rf "${TEMP_DIR}"
  [[ -z "${STAGE_DIR}" ]] || rm -rf "${STAGE_DIR}"
}
trap cleanup EXIT

log() { printf '\n[%s] %s\n' "$(date +%H:%M:%S)" "$*"; }
fail() { echo "$*" >&2; exit 1; }
require_cmd() { command -v "$1" >/dev/null 2>&1 || fail "Required command not found: $1"; }

# The checks run before any building, so a missing key or a wrong password fails straight away.
prepare_mac_signing() {
  [[ "${SIGN}" -eq 1 ]] || return 0
  require_cmd codesign
  require_cmd security
  [[ -f "${ENTITLEMENTS}" ]] || fail "Entitlements file not found: ${ENTITLEMENTS}"
  [[ -n "${SIGN_APP_IDENTITY}" ]] || SIGN_APP_IDENTITY="$(find_identity 'Developer ID Application')"
  [[ -n "${SIGN_PKG_IDENTITY}" ]] || SIGN_PKG_IDENTITY="$(find_identity 'Developer ID Installer')"
  [[ -n "${SIGN_APP_IDENTITY}" && -n "${SIGN_PKG_IDENTITY}" ]] ||
    fail "Could not find both a Developer ID Application and a Developer ID Installer identity (security find-identity -v)."
  log "Signing the app with ${SIGN_APP_IDENTITY}, the installer with ${SIGN_PKG_IDENTITY}"
  if [[ "${NOTARIZE}" -eq 1 ]]; then
    xcrun notarytool history --keychain-profile "${NOTARY_PROFILE}" >/dev/null 2>&1 ||
      fail "Notary profile '${NOTARY_PROFILE}' is not working. Create it with:
  xcrun notarytool store-credentials \"${NOTARY_PROFILE}\" --apple-id <id> --team-id <team> --password <app-specific-password>"
  fi
}

# The SHA-1 hash of the valid "$1" certificate that expires last: a renewed certificate has the same name as the
# one it replaces, so a name alone could pick the old one, or be refused as ambiguous.
find_identity() {
  local hash end epoch best="" best_epoch=0
  for hash in $(security find-identity -v | awk -v kind="\"$1:" 'index($0, kind) { print $2 }'); do
    end="$(security find-certificate -a -c "$1" -Z -p |
      awk -v hash="${hash}" '/^SHA-1 hash:/ { on = ($3 == hash) } on && /BEGIN CERT/ { pem = 1 } pem { print } /END CERT/ { pem = 0 }' |
      openssl x509 -noout -enddate | cut -d= -f2)"
    epoch="$(LC_ALL=C date -j -u -f "%b %e %T %Y %Z" "${end}" +%s)"
    if (( epoch > best_epoch )); then best="${hash}"; best_epoch="${epoch}"; fi
  done
  echo "${best}"
}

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

# codesign takes everything in Contents/MacOS for code and refuses a bundle with other files there: drop the debug
# symbols and the itch manifest (no use inside the .app) and move the licences to Resources.
tidy_app() {
  local contents="$1/Contents"
  # the installer makes root the owner, so a file only its owner can read could not be read by the player
  chmod -R u+rwX,go+rX "$1"
  find "${contents}/MacOS" -maxdepth 1 -type f \( -name "*.pdb" -o -name ".itch.toml" \) -delete
  if [[ -d "${contents}/MacOS/licenses" ]]; then
    rm -rf "${contents}/Resources/licenses"
    mv "${contents}/MacOS/licenses" "${contents}/Resources/licenses"
  fi
}

# Signs every Mach-O file inside the bundle, then the bundle, with the hardened runtime and a secure timestamp
# (notarisation needs both).
sign_app() {
  local app="$1" file main
  log "Signing ${app}"
  main="${app}/Contents/MacOS/$(/usr/libexec/PlistBuddy -c "Print :CFBundleExecutable" "${app}/Contents/Info.plist")"
  # The libraries first. The main program is signed with the bundle, last: codesign refuses to sign it while anything
  # beside it is still unsigned.
  while IFS= read -r file; do
    [[ "${file}" != "${main}" ]] || continue
    if file -b "${file}" | grep -q "Mach-O"; then
      codesign --force --options runtime --timestamp --entitlements "${ENTITLEMENTS}" --sign "${SIGN_APP_IDENTITY}" "${file}"
    fi
  done < <(find "${app}/Contents" -type f)
  codesign --force --options runtime --timestamp --entitlements "${ENTITLEMENTS}" --sign "${SIGN_APP_IDENTITY}" "${app}"
  codesign --verify --deep --strict --verbose=2 "${app}"
}

notarize_pkg() {
  local pkg="$1" output id
  log "Sending ${pkg} to Apple (this can take a few minutes)"
  output="$(xcrun notarytool submit "${pkg}" --keychain-profile "${NOTARY_PROFILE}" --wait 2>&1)" || true
  echo "${output}"
  if ! grep -q "status: Accepted" <<<"${output}"; then
    id="$(sed -n 's/^ *id: *//p' <<<"${output}" | head -n 1)"
    fail "Notarisation was not accepted. See why with: xcrun notarytool log ${id} --keychain-profile ${NOTARY_PROFILE}"
  fi
  xcrun stapler staple "${pkg}"
  spctl -a -vv -t install "${pkg}" || true
}

# MonoPack leaves the universal .app as a folder or only inside the macOS archive; find it in either.
package_macos_pkg() {
  local app archive pkg sign_args=()
  app="$(find "${DESKTOP_OUT_DIR}" -type d -name "*.app" | head -n 1)"
  if [[ -z "${app}" ]]; then
    archive="$(find "${DESKTOP_OUT_DIR}" -type f \( -name "*osx*" -o -name "*universal*" -o -name "*macos*" \) \( -name "*.zip" -o -name "*.tar.gz" \) | head -n 1)"
    [[ -n "${archive}" ]] || fail "No macOS .app or archive in ${DESKTOP_OUT_DIR}"
    TEMP_DIR="$(mktemp -d)"
    if [[ "${archive}" == *.zip ]]; then ditto -x -k "${archive}" "${TEMP_DIR}"; else tar -xzf "${archive}" -C "${TEMP_DIR}"; fi
    app="$(find "${TEMP_DIR}" -type d -name "*.app" | head -n 1)"
    [[ -n "${app}" ]] || fail "No .app inside ${archive}"
  fi

  tidy_app "${app}"
  if [[ "${SIGN}" -eq 1 ]]; then
    sign_app "${app}"
    sign_args=(--sign "${SIGN_PKG_IDENTITY}")
  fi

  pkg="${DESKTOP_OUT_DIR}/VectorRumble-macos-${BUILD_NUMBER}.pkg"
  log "Building ${pkg}"
  # Left to itself the installer "relocates": it updates any copy of the app it knows of, wherever that is, instead of
  # installing into /Applications. A component list turns that off, and pkgbuild takes one only with a root folder.
  STAGE_DIR="$(mktemp -d)"
  ditto "${app}" "${STAGE_DIR}/root/$(basename "${app}")"
  pkgbuild --analyze --root "${STAGE_DIR}/root" "${STAGE_DIR}/components.plist"
  /usr/libexec/PlistBuddy -c "Set :0:BundleIsRelocatable false" "${STAGE_DIR}/components.plist"
  pkgbuild --root "${STAGE_DIR}/root" --component-plist "${STAGE_DIR}/components.plist" --install-location "/Applications" \
    --identifier "${PKG_IDENTIFIER}" --version "${PKG_VERSION}" ${sign_args[@]+"${sign_args[@]}"} "${pkg}"

  if [[ "${NOTARIZE}" -eq 1 ]]; then
    notarize_pkg "${pkg}"
  else
    log "The pkg is not notarised (use --notarize for a release)"
  fi

  # The signed pkg replaces the unsigned macOS archive, which must not be uploaded by mistake
  if [[ "${SIGN}" -eq 1 ]]; then
    find "${DESKTOP_OUT_DIR}" -maxdepth 1 -type f \( -name "*osx*" -o -name "*universal*" \) \( -name "*.zip" -o -name "*.tar.gz" \) -delete
  fi
}

package_desktop() {
  mkdir -p "${DESKTOP_OUT_DIR}"
  log "Packaging the desktop builds (${DESKTOP_RIDS})"
  (cd "${ROOT_DIR}" && dotnet tool restore && dotnet monopack -p "${DESKTOP_PROJECT}" -o "${DESKTOP_OUT_DIR}" \
    -rids "${DESKTOP_RIDS}" --macos-universal -i "${INFO_PLIST}" -c "${ICNS_FILE}" -v \
    --publish-args "-p:Configuration=${CONFIGURATION} -p:PublishSingleFile=true")
  package_macos_pkg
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
  find "${ANDROID_OUT_DIR}" -name "*.apk" -exec touch {} +
}

for cmd in dotnet find mktemp; do require_cmd "${cmd}"; done
if [[ "${SKIP_DESKTOP}" -eq 0 ]]; then
  for cmd in pkgbuild ditto tar; do require_cmd "${cmd}"; done
  prepare_mac_signing
fi
[[ "${SKIP_ANDROID}" -eq 1 ]] || prepare_android_signing

[[ "${SKIP_DESKTOP}" -eq 1 ]] || package_desktop
[[ "${SKIP_ANDROID}" -eq 1 ]] || publish_android

log "Done: ${ARTIFACTS_ROOT}"
find "${ARTIFACTS_ROOT}" -maxdepth 2 -type f \( -name "*.zip" -o -name "*.tar.gz" -o -name "*.pkg" -o -name "*.apk" -o -name "*.aab" \) -path "*${BUILD_NUMBER}*" | sort
