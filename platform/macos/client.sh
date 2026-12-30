# The launcher can patch the game before starting it. Keep all patchable
# paths private, including expansion data and boot files. Never write to a
# previous client, the regular installation or one of its links.
cloner="$here/bin/xiv-clone"
[[ -x "$cloner" ]] || fail "Missing xiv-clone. Extract the entire Apple Silicon package."
game=${XIVHEADLESS_GAME_ROOT:-"$(preference GamePath "$xom/ffxiv")"}
[[ "$game" = /* && -d "$game/boot" && -d "$game/game" ]] || fail "Set XIVHEADLESS_GAME_ROOT to the updated FFXIV folder containing boot and game."
game=$(cd -P "$game" && pwd)
clients=${XIVHEADLESS_CLIENT_ROOT:-"$home"}
[[ "$clients" = /* && -d "$clients" && ! -L "$clients" ]] || fail "XIVHEADLESS_CLIENT_ROOT must be an existing directory."
clients=$(cd -P "$clients" && pwd)
[[ "$home/" != "$game/"* && "$game/" != "$home/"* && "$clients/" != "$game/"* ]] ||
    fail "Keep the client directory outside the regular game installation."
[[ ! -L "$game/game" && ! -L "$home/Config" ]] || fail "Invalid game or profile path."
trees=(boot game/sqpack game/movie)
for item in "${trees[@]}"; do
    [[ -d "$game/$item" && ! -L "$game/$item" ]] || fail "Missing or linked $item."
done

boot=("$game/boot/ffxivboot.exe" "$game/boot/ffxivboot64.exe" "$game/boot/ffxivlauncher64.exe" "$game/boot/ffxivupdater64.exe")
sources=("$game/game/ffxiv_dx11.exe" "$game/game/ffxivgame.ver")
for file in "${boot[@]}" "${sources[@]}"; do
    [[ -f "$file" && ! -L "$file" ]] || fail "Missing or linked $file. Update the game in XIV on Mac."
done
if [[ -f "$game/boot/ffxivboot.ver" ]]; then boot+=("$game/boot/ffxivboot.ver"); fi
for name in ffxivgame.bck fileinfo.fiin bink2w32.dll bink2w64.dll nvngx_dlss.dll XInputXIV3.dll XInputXIV9.dll; do
    if [[ -f "$game/game/$name" ]]; then
        [[ ! -L "$game/game/$name" ]] || fail "Linked dependency $name."
        sources+=("$game/game/$name")
    fi
done

tree_stamp() {
    local item
    for item in "${trees[@]}"; do
        "$cloner" "$1" "$2/$item" || return 1
    done | shasum -a 256 | cut -c 1-64
}

stamp=$(tree_stamp stamp "$game")
[[ "$stamp" =~ ^[0-9a-f]{64}$ ]] || fail "Could not inspect the regular game installation."
key=$({
    printf 'apfs-v1 %s\n' "$stamp"
    shasum -a 256 < "$renderer" || exit 1
    shasum -a 256 "${boot[@]}" "${sources[@]}" || exit 1
} | shasum -a 256 | cut -c 1-20)
[[ "$key" =~ ^[0-9a-f]{20}$ ]] || fail "Cannot identify the client build."
client="$clients/Client-$key"

verify_client() {
    local root="$1" file copy actual
    [[ -d "$root" && ! -L "$root" && -d "$root/game" && ! -L "$root/game" ]] || fail "Invalid client directory."
    actual=$(tree_stamp verify "$root") || fail "Private data check failed. Launch cancelled."
    [[ "$actual" = "$stamp" ]] || fail "The dedicated data has changed. Update the regular installation first."
    for file in "${boot[@]}" "${sources[@]}" "$renderer"; do
        if [[ "$file" = "$renderer" ]]; then
            copy="$root/game/dxgi.dll"
        else
            copy="$root/${file#"$game/"}"
        fi
        [[ -f "$copy" && ! -L "$copy" && ! "$copy" -ef "$file" ]] && cmp -s "$file" "$copy" ||
            fail "Client copy mismatch. Launch cancelled."
    done
}

prepare_client() (
    stage=
    cleanup_stage() {
        if [[ "$stage" = "$clients"/Prepare.???????? && -d "$stage" && ! -L "$stage" ]]; then
            rm -rf "$stage"
        fi
    }
    trap cleanup_stage EXIT
    stage=$(mktemp -d "$clients/Prepare.XXXXXXXX")
    mkdir "$stage/game"
    printf 'Creating private APFS clones of the game files...\n'
    for item in "${trees[@]}"; do
        "$cloner" clone "$game/$item" "$stage/$item"
    done
    cp "${sources[@]}" "$stage/game/"
    cp "$renderer" "$stage/game/dxgi.dll"
    verify_client "$stage"
    # An exclusive rename publishes the exact directory we just verified.
    # Only a collision requires inspecting another process's client.
    if "$cloner" publish "$stage" "$client"; then
        stage=
    elif [[ $? -eq 2 ]]; then
        verify_client "$client"
    else
        fail "Could not publish the private client. Retry after checking the destination."
    fi
)
if [[ -e "$client" || -L "$client" ]]; then
    verify_client "$client"
else
    prepare_client
fi
mkdir -p "$home/Config"
printf 'Private client verified.\n'
