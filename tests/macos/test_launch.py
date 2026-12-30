"""Exercise the XOM launch contract with harmless local fixtures. No game or Wine required."""
from pathlib import Path
from tempfile import TemporaryDirectory
import os
import shutil
import subprocess
import sys
import unittest


ROOT = Path(__file__).resolve().parents[2]


def executable(path, body):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text("#!/bin/bash\nset -eu\n" + body + "\n", encoding="utf8")
    path.chmod(0o755)


class Launch(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        build = TemporaryDirectory(prefix="XIVHeadless native tests ")
        cls.addClassCleanup(build.cleanup)
        cls.cloner = Path(build.name) / "xiv-clone"
        sources = [ROOT / "platform/macos/clone.c"]
        if sys.platform == "linux":
            sources += ["-DXIV_CLONE_TEST", Path(__file__).with_name("clone_stub.c")]
        subprocess.run(["cc", "-std=gnu11", "-Wall", "-Wextra", "-Werror", *sources,
                        "-o", cls.cloner], check=True)

    def setUp(self):
        temp = TemporaryDirectory(prefix="XIVHeadless test ")
        self.addCleanup(temp.cleanup)
        self.home = home = Path(temp.name).resolve()
        support = home / "Library/Application Support"
        xom = support / "XIV on Mac"
        self.state = support / "XIVHeadless"
        (xom / "wineprefix/drive_c/windows/system32").mkdir(parents=True)
        self.game = home / "ゲーム FF14"
        (self.game / "boot").mkdir(parents=True)
        (self.game / "game/sqpack").mkdir(parents=True)
        (self.game / "game/movie").mkdir()
        for part in ("boot/ffxivboot.exe", "boot/ffxivboot64.exe", "boot/ffxivlauncher64.exe",
                     "boot/ffxivupdater64.exe", "game/ffxiv_dx11.exe", "game/ffxivgame.ver",
                     "game/movie/clip", "game/sqpack/asset", "game/dxgi.dll"):
            (self.game / part).write_text("source " + part)

        bundle = home / "Custom Apps/XIV on Mac.app"
        contents = bundle / "Contents"
        (contents / "Resources/wine/lib/wine").mkdir(parents=True)
        (contents / "Info.plist").touch()
        executable(home / "bin/plutil", """
if [[ "$2" = CFBundleIdentifier ]];then echo mock.xom;else echo 'XIV on Mac';fi
""")
        executable(home / "bin/defaults", """
[[ "$1" = read && "$2" = mock.xom ]] || exit 6
case "$3" in
    GamePath) printf '%s\\n' "$HOME/ゲーム FF14" ;;
    MsyncSetting) echo 0 ;;
    *) exit 7 ;;
esac
""")
        executable(contents / "MacOS/XIV on Mac", """
[[ $# = 6 && "$1" = -GamePath && "$3" = -GameConfigPath && "$5" = -AutoLogin && "$6" = NO ]]
[[ "$XIVHEADLESS_DRIVER" = texture && "$XIVHEADLESS_SURFACE" = texture ]]
[[ -z "${WINEPREFIX:-}" && -z "${WINEDLLOVERRIDES:-}" ]]
[[ -d "$4" && "$4" = "$HOME/Library/Application Support/XIVHeadless/Config" ]]
printf '%s\\n' "$2" "$XIVHEADLESS_DISPLAY" > "$HOME/launch"
""")
        executable(contents / "Resources/wine/bin/wine", """
[[ -d "$WINEPREFIX/drive_c/windows/system32" && -d "$WINEDLLPATH" && "$WINEMSYNC" = 0 ]]
[[ "$WINEDLLOVERRIDES" = *dxgi=n,b* ]]
if [[ "$1" = */XIVHeadless.Session.exe ]];then
    if [[ "$2" = probe ]]; then
        [[ "$3" = 92 && "${FAIL_SESSION:-0}" = 0 ]] || exit 2
        echo 'Probe preview: 1280x720'
        touch "$HOME/released"
        exit 0
    fi
    shift; printf '%s\\n' "$@" > "$HOME/session"; exit 0
fi
[[ -f "$1" && -f "$PWD/dxgi.dll" && "$2" = texture ]]
if [[ "$3" = watch ]]; then
    [[ "$XIVHEADLESS_DISPLAY" = switchable ]]
    echo session >> "$HOME/checks"
    printf 'Waiting for session probe PID=92\\r\\n'
    for ((i=0; i<25; ++i)); do
        [[ ! -f "$HOME/released" ]] || break
        sleep 0.05
    done
    [[ -f "$HOME/released" ]] || exit 1
    echo 'Session probe released preview'
else
    [[ "$3" = surface ]]
    echo "$XIVHEADLESS_DISPLAY" >> "$HOME/checks"
fi
[[ "${FAIL_PROBE:-0}" = 0 ]] || exit 2
echo 'WM_NCCREATE: 0, IsWindow: 0'
echo 'Texture OutputWindow=NULL'
echo "Surface: schema=2 windows=${WINDOWS:-0} frames=45"
echo "WineMetal loaded: ${METAL:-1}"
""")
        package = home / "XIVHeadless Mac"
        (package / "bin/probe").mkdir(parents=True)
        (package / "bin/probe/dxgi.dll").write_text("dedicated")
        (package / "bin/probe/XIVHeadless.RenderTest.exe").touch()
        (package / "bin/XIVHeadless.Session.exe").touch()
        (package / "lib").mkdir()
        shutil.copyfile(ROOT / "platform/macos/client.sh", package / "lib/client.sh")
        shutil.copy(self.cloner, package / "bin/xiv-clone")
        self.script = package / "XIVHeadless.command"
        shutil.copyfile(ROOT / "platform/macos/XIVHeadless.command", self.script)
        self.env = {"HOME": str(home), "PATH": f"{home}/bin:/usr/bin:/bin",
                    "XIVHEADLESS_XOM_APP": str(bundle), "LC_ALL": "C", "TMPDIR": str(home)}

    def invoke(self, *args, ok=True, **extra):
        result = subprocess.run(["/bin/bash", str(self.script), *args], cwd=self.home,
                                env={**self.env, **extra}, capture_output=True, timeout=20)
        self.assertEqual(result.returncode == 0, ok, (result.stdout, result.stderr))

    def launched(self):
        path, mode = (self.home / "launch").read_text().splitlines()
        return Path(path), mode

    def test_check_only(self):
        self.invoke("check")
        self.assertEqual((self.home / "checks").read_text().splitlines(), ["fixed", "switchable", "session"])
        self.assertFalse((self.home / "launch").exists())
        self.assertFalse(list(self.state.glob("Client-*")))
        self.assertFalse(list(self.state.glob("Probe.*")))

    def test_check_fails_if_preview_transfer_fails(self):
        self.invoke("check", FAIL_SESSION="1", ok=False)
        self.assertFalse((self.home / "launch").exists())
        self.assertFalse(list(self.state.glob("Probe.*")))

    def test_moving_archive_reuses_client(self):
        self.invoke("fixed")
        client, _ = self.launched()
        new = self.home / "Renamed"
        self.script.parent.rename(new)
        self.script = new / self.script.name
        self.invoke("switchable")
        self.assertEqual(self.launched(), (client, "switchable"))
        self.assertEqual(list(self.state.glob("Client-*")), [client])

    def test_boot_update_and_tamper(self):
        self.invoke("fixed")
        client, _ = self.launched()
        (client / "boot/ffxivlauncher64.exe").write_text("changed")
        (self.home / "launch").unlink()
        self.invoke("fixed", ok=False)
        self.assertFalse((self.home / "launch").exists())
        (self.game / "boot/ffxivlauncher64.exe").write_text("next version")
        self.invoke("fixed")
        self.assertNotEqual(client, self.launched()[0])

    def test_private_data_and_dedicated_files(self):
        self.invoke()
        client, mode = self.launched()
        self.assertEqual(mode, "switchable")
        self.assertEqual(client.parent, self.state)
        for file in ("movie/clip", "sqpack/asset"):
            copy, original = client / "game" / file, self.game / "game" / file
            self.assertFalse(copy.parent.is_symlink())
            self.assertFalse(copy.samefile(original))
            self.assertEqual(copy.read_bytes(), original.read_bytes())
        self.assertFalse((client / "game/ffxiv_dx11.exe").samefile(self.game / "game/ffxiv_dx11.exe"))
        self.assertEqual((client / "game/dxgi.dll").read_text(), "dedicated")
        self.assertEqual((self.game / "game/dxgi.dll").read_text(), "source game/dxgi.dll")
        self.invoke("fixed")
        self.assertEqual(self.launched(), (client, "fixed"))
        (self.game / "game/ffxivgame.ver").write_text("updated")
        self.invoke("fixed")
        self.assertNotEqual(client, self.launched()[0])
        self.assertEqual((client / "game/ffxivgame.ver").read_text(), "source game/ffxivgame.ver")

    def test_failed_probe_does_not_launch(self):
        for values in (dict(METAL="0"), dict(WINDOWS="1"), dict(FAIL_PROBE="1")):
            self.invoke("fixed", ok=False, **values)
            self.assertFalse((self.home / "launch").exists())
            self.assertFalse(list(self.state.glob("Client-*")))

    def test_prepare_on_custom_volume_never_runs_wine_or_the_game(self):
        volume = self.home / "外付け client"
        volume.mkdir()
        self.invoke("prepare", XIVHEADLESS_CLIENT_ROOT=str(volume))
        client, = volume.glob("Client-*")
        self.assertFalse((self.home / "checks").exists())
        self.assertFalse((self.home / "launch").exists())
        self.invoke("fixed", XIVHEADLESS_CLIENT_ROOT=str(volume))
        self.assertEqual(self.launched(), (client, "fixed"))

    def test_retry_after_interrupted_prepare(self):
        self.invoke("prepare")
        client, = self.state.glob("Client-*")
        partial = self.state / "Prepare.deadbeef"
        client.rename(partial)
        (partial / "game/movie/clip").unlink()
        # Old builds used a per-client mkdir lock. A forced exit left it behind.
        legacy = client.with_suffix(".prepare")
        legacy.mkdir()
        self.invoke("prepare")
        self.assertTrue((client / "game/movie/clip").is_file())
        self.assertTrue(legacy.is_dir())
        self.assertTrue(partial.is_dir())
        self.assertFalse((partial / "game/movie/clip").exists())
        self.assertFalse((self.home / "launch").exists())

    def test_verify_each_client_once_per_prepare(self):
        helper = self.script.parent / "bin/xiv-clone"
        helper.rename(helper.with_name("real-clone"))
        executable(helper, """
if [[ "$1" = verify ]]; then basename "$2" >> "$HOME/verified"; fi
exec "${0%/*}/real-clone" "$@"
""")
        for _ in range(2):
            self.invoke("prepare")
            report = self.home / "verified"
            self.assertCountEqual(report.read_text().splitlines(), ["boot", "movie", "sqpack"])
            report.unlink()

    def test_publish_collision_rejects_unverified_winner(self):
        helper = self.script.parent / "bin/xiv-clone"
        helper.rename(helper.with_name("real-clone"))
        executable(helper, """
if [[ "$1" = publish ]]; then mkdir "$3"; fi
exec "${0%/*}/real-clone" "$@"
""")
        self.invoke("fixed", ok=False)
        self.assertFalse((self.home / "launch").exists())
        self.assertFalse(list(self.state.glob("Prepare.*")))

    def test_publish_refuses_even_an_empty_destination(self):
        stage = self.home / "Prepare.01234567"
        destination = self.home / "Client-existing"
        stage.mkdir()
        destination.mkdir()
        (stage / "ready").touch()
        result = subprocess.run([self.cloner, "publish", stage, destination], capture_output=True)
        self.assertEqual(result.returncode, 2, result.stderr)
        self.assertEqual(list(destination.iterdir()), [])
        self.assertTrue((stage / "ready").exists())

    def test_two_preparations_share_one_complete_client(self):
        jobs = [subprocess.Popen(["/bin/bash", str(self.script), "prepare"], cwd=self.home,
                                 env=self.env, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
                for _ in range(2)]
        results = [job.communicate(timeout=20) for job in jobs]
        for job, output in zip(jobs, results):
            self.assertEqual(job.returncode, 0, output)
            self.assertIn(b"Private client verified", output[0])
        client, = self.state.glob("Client-*")
        self.assertTrue((client / "game/movie/clip").is_file())
        self.assertFalse(list(self.state.glob("Prepare.*")))
        self.assertFalse((self.home / "launch").exists())

    def test_patch_never_writes_through(self):
        self.invoke("fixed")
        client, _ = self.launched()
        (self.home / "launch").unlink()
        (client / "game/sqpack/asset").write_text("dedicated patch")
        (client / "game/movie/clip").unlink()
        self.assertEqual((self.game / "game/sqpack/asset").read_text(), "source game/sqpack/asset")
        self.assertEqual((self.game / "game/movie/clip").read_text(), "source game/movie/clip")
        self.invoke("fixed", ok=False)
        self.assertFalse((self.home / "launch").exists())

    def test_source_patch_generates_new_client(self):
        self.invoke("fixed")
        first, _ = self.launched()
        expansion = self.game / "game/sqpack/ex5"
        expansion.mkdir()
        (expansion / "ex5.ver").write_text("new release")
        self.invoke("fixed")
        second, _ = self.launched()
        self.assertNotEqual(second, first)
        self.assertEqual((second / "game/sqpack/ex5/ex5.ver").read_text(), "new release")
        self.assertFalse((first / "game/sqpack/ex5").exists())

    @unittest.skipUnless(sys.platform == "linux", "Linux fault injection only")
    def test_no_clone_support_never_falls_back_to_copy(self):
        self.invoke("fixed", ok=False, NO_CLONES="1")
        self.assertFalse(list(self.state.glob("Client-*")))
        self.assertFalse(list(self.state.glob("Prepare.*")))
        self.assertFalse((self.home / "launch").exists())

    def test_refuse_client_inside_game(self):
        self.invoke("prepare", ok=False, XIVHEADLESS_CLIENT_ROOT=str(self.game / "game/movie"))
        self.assertEqual(list((self.game / "game/movie").iterdir()), [self.game / "game/movie/clip"])

    def test_refuse_nested_link_to_original(self):
        self.invoke("fixed")
        client, _ = self.launched()
        (self.home / "launch").unlink()
        target = client / "game/sqpack/asset"
        target.unlink()
        os.link(self.game / "game/sqpack/asset", target)
        self.invoke("fixed", ok=False)
        self.assertFalse((self.home / "launch").exists())
        target.unlink()
        target.symlink_to(self.game / "game/sqpack/asset")
        self.invoke("fixed", ok=False)
        self.assertFalse((self.home / "launch").exists())

    def test_refuse_changed_client(self):
        self.invoke("switchable")
        client, _ = self.launched()
        (self.home / "launch").unlink()
        (client / "game/dxgi.dll").write_text("replaced")
        self.invoke("switchable", ok=False)
        self.assertFalse((self.home / "launch").exists())

    def test_refuse_redirected_assets(self):
        self.invoke("fixed")
        client, _ = self.launched()
        (self.home / "launch").unlink()
        (client / "game/movie").rename(client / "game/old-movie")
        (client / "game/movie").symlink_to(self.game / "game/sqpack")
        self.invoke("fixed", ok=False)
        self.assertFalse((self.home / "launch").exists())

    def test_verify_and_preview_never_start_a_game(self):
        self.invoke("verify")
        self.assertEqual((self.home / "session").read_text().strip(), "verify")
        self.invoke("preview", "101")
        self.assertEqual((self.home / "session").read_text().splitlines(), ["preview", "101"])
        self.invoke("world", "55")
        self.assertEqual((self.home / "session").read_text().splitlines(), ["world", "55"])
        self.invoke("measure", "73")
        self.assertEqual((self.home / "session").read_text().splitlines(), ["measure", "73"])
        self.invoke("world", "0", ok=False)
        self.invoke("verify", "-1", ok=False)
        self.invoke("preview", "1;invalid", ok=False)
        self.assertFalse((self.home / "launch").exists())

    def test_missing_source(self):
        self.invoke("fixed", XIVHEADLESS_GAME_ROOT=str(self.home / "missing"), ok=False)
        self.assertFalse((self.home / "launch").exists())


if __name__ == "__main__":
    unittest.main()
