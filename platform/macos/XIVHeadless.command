#!/bin/bash
# Run inside the existing XIV on Mac environment. No global Wine overrides.
set -euo pipefail
umask 077
here=$(cd -P "$(dirname "$0")" && pwd)
app=${XIVHEADLESS_XOM_APP:-"/Applications/XIV on Mac.app"}
support="$HOME/Library/Application Support"
xom="$support/XIV on Mac"
home="$support/XIVHeadless"
mode=${1:-switchable}

fail() { printf '%s\n' "$*" >&2; exit 1; }
session=0
case "$mode" in
    check|prepare|fixed|switchable)
        [[ $# -le 1 ]] || fail "Unexpected argument." ;;
    verify|world|measure|preview)
        [[ $# -eq 1 || ( $# -eq 2 && ${2:-} =~ ^[1-9][0-9]*$ ) ]] || fail "Specify a numeric Wine PID."
        session=1 ;;
    *) fail "Usage: XIVHeadless.command [check|prepare|fixed|switchable|verify [PID]|world [PID]|measure [PID]|preview [PID]]" ;;
esac

plist="$app/Contents/Info.plist"
[[ -f "$plist" ]] || fail "XIV on Mac.app not found. Set XIVHEADLESS_XOM_APP to its full path."
bundle=$(plutil -extract CFBundleIdentifier raw -o - "$plist")
executable=$(plutil -extract CFBundleExecutable raw -o - "$plist")
launcher="$app/Contents/MacOS/$executable"
runtime="$app/Contents/Resources/wine"
wine="$runtime/bin/wine"
[[ -x "$wine" ]] || wine="$runtime/bin/wine64"
[[ -x "$launcher" && -x "$wine" && -d "$runtime/lib/wine" ]] || fail "Unsupported XIV on Mac bundle."
[[ -d "$xom/wineprefix/drive_c/windows/system32" ]] || fail "Finish XIV on Mac setup and update FFXIV first."

preference() {
    defaults read "$bundle" "$1" 2>/dev/null || printf '%s\n' "$2"
}

# Match the bundled Wine loader and prefix used by XIV on Mac. The launcher
# sets these itself, so keep changes local to the probe and the viewer.
run_wine() (
    export WINEPREFIX="$xom/wineprefix" WINEDLLPATH="$runtime/lib/wine"
    export WINEDLLOVERRIDES='msquic=;icuuc=d;mscoree=n,b;d3d11=n,b;dxgi=n,b;d3dcompiler_47=n,b'
    export WINEMSYNC="$(preference MsyncSetting 1)" DXMT_ENABLE_NVEXT=1
    export WINEDEBUG=-all
    "$wine" "$@"
)

if (( session )); then
    cd "$here/bin"
    run_wine "$here/bin/XIVHeadless.Session.exe" "$@"
    exit
fi

[[ ! -L "$home" ]] || fail "The profile root must not be a symbolic link."
mkdir -p "$home"
renderer="$here/bin/probe/dxgi.dll"
probe="$here/bin/probe/XIVHeadless.RenderTest.exe"
[[ -f "$renderer" && -f "$probe" ]] || fail "Extract the complete XIVHeadless archive first."
export XIVHEADLESS_DRIVER=texture XIVHEADLESS_SURFACE=texture
unset XIVHEADLESS_HIDE
probe_session() (
    # The Wine PID is different from the shell job's PID. Use the one
    # announced by our own test app, even if other tests are running.
    run_wine "$dir/XIVHeadless.RenderTest.exe" texture watch >> "$report" 2>&1 &
    task=$!
    pid=
    for ((i=0; i<300; ++i)); do
        kill -0 "$task" 2>/dev/null || break
        while IFS= read -r line; do
            if [[ "$line" = "Waiting for session probe PID="* ]]; then
                pid=${line#*=}
                pid=${pid%$'\r'}
                break
            fi
        done < "$report"
        [[ -z "$pid" ]] || break
        sleep 0.1
    done
    rc=0
    if [[ "$pid" =~ ^[1-9][0-9]*$ ]]; then
        (cd "$here/bin" && run_wine "$here/bin/XIVHeadless.Session.exe" probe "$pid") >> "$report" 2>&1 || rc=1
    else
        rc=1
    fi
    wait "$task" || rc=1
    [[ "$rc" = 0 ]] && grep -Fq 'Probe preview: 1280x720' "$report" &&
        grep -Fq 'Session probe released preview' "$report"
)
probe_mode() (
    export XIVHEADLESS_DISPLAY="$1"
    # Keep the probe and its log away from the game and the package.
    dir=$(mktemp -d "$home/Probe.XXXXXXXX")
    trap 'rm -f "$dir/XIVHeadless.RenderTest.exe" "$dir/dxgi.dll" "$dir/ReShade.log" "$dir/ReShade.ini"; rmdir "$dir" 2>/dev/null || true' EXIT
    cp "$probe" "$renderer" "$dir/"
    cd "$dir"
    report="$home/check-$1.log"
    [[ ! -L "$report" ]] || fail "Invalid report path."
    printf 'Testing %s mode with the bundled Wine runtime...\n' "$1"
    if [[ "$1" = session ]]; then
        export XIVHEADLESS_DISPLAY=switchable
        : > "$report"
        probe_session || fail "Preview transfer test failed. See $report"
    elif ! run_wine "$dir/XIVHeadless.RenderTest.exe" texture surface > "$report" 2>&1; then
        fail "Surface test failed. See $report"
    fi
    grep -Fq 'WM_NCCREATE: 0, IsWindow: 0' "$report" &&
        grep -Fq 'Texture OutputWindow=NULL' "$report" &&
        grep -Fq 'Surface: schema=2 windows=0' "$report" &&
        grep -Fq 'WineMetal loaded: 1' "$report" ||
        fail "No verified windowless DXMT surface. See $report"
    printf 'DXMT %s surface verified.\n' "$1"
)

if [[ "$mode" = check ]]; then
    probe_mode fixed
    probe_mode switchable
    probe_mode session
    exit
fi

if [[ "$mode" != prepare ]]; then probe_mode "$mode"; fi
source "$here/lib/client.sh"
if [[ "$mode" = prepare ]]; then exit; fi
export XIVHEADLESS_DISPLAY="$mode"
printf 'Starting XIV on Mac in %s mode using the private client.\n' "$mode"
# Override the directories and require manual sign-in for this invocation.
exec "$launcher" -GamePath "$client" -GameConfigPath "$home/Config" -AutoLogin NO
