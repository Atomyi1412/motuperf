from __future__ import annotations

import sys
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "csharp_perf_monitor" / "tools"))

import ios_process_list as process_list  # noqa: E402


def _app(pid: int, name: str, bundle: str) -> dict[str, object]:
    return {
        "pid": pid,
        "name": name,
        "bundleIdentifier": bundle,
        "displayLocalizedAppName": name,
        "isApplication": True,
    }


def _web(pid: int) -> dict[str, object]:
    return {
        "pid": pid,
        "name": "com.apple.WebKit.WebContent",
        "isApplication": False,
    }


class LegacyIosProcessTests(unittest.TestCase):
    def setUp(self) -> None:
        self.path = "/var/containers/Bundle/Application/A/Game.app"
        self.app = dict(pid=42, name="Game", display_name="游戏", bundle_id="com.example.game",
                        realAppName=self.path + "/Game", isApplication=True, PrivateMetadata="exclude")
        self.state = dict(pid=42, state_description="Running", execName="/private" + self.path)

    def test_legacy_snapshot_preserves_tidevice_identity_and_adds_only_picker_fields(self) -> None:
        rows = process_list.legacy_process_rows([self.app], [self.state])
        self.assertEqual(rows, [dict(pid=42, name="Game", display_name="游戏", bundle_id="com.example.game",
                                     applicationState="Running", foregroundApplication=True)])

    def test_missing_suspended_and_mismatched_snapshots_allow_manual_selection_only(self) -> None:
        for states in ([], [dict(self.state, state_description="Suspended")],
                       [dict(self.state, execName=self.path + ".other")], [dict(self.state, pid=99)]):
            with self.subTest(states=states):
                row, = process_list.legacy_process_rows([self.app], states)
                self.assertEqual(row["bundle_id"], "com.example.game")
                self.assertFalse(row["foregroundApplication"])

    def test_legacy_ambiguous_or_unidentified_apps_are_not_selected(self) -> None:
        other = dict(self.app, pid=43, realAppName=self.path.replace("/A/", "/B/") + "/Game")
        other_state = dict(self.state, pid=43, execName=self.path.replace("/A/", "/B/"))
        rows = process_list.legacy_process_rows([self.app, other], [self.state, other_state])
        self.assertFalse(any(row["foregroundApplication"] for row in rows))
        switched = process_list.legacy_process_rows([self.app], [self.state, other_state])
        self.assertFalse(switched[0]["foregroundApplication"])
        for app in (dict(self.app, isApplication=False), dict(self.app, bundle_id=""),
                    dict(self.app, foregroundRunning=False)):
            self.assertFalse(process_list.legacy_process_rows([app], [self.state])[0]["foregroundApplication"])


class IosProcessOwnershipTests(unittest.TestCase):
    def test_explicit_foreground_survives_missing_notification_snapshot(self) -> None:
        game = _app(639, "appstore", "com.scientist.twios")
        game.update(foregroundRunning=True, realAppName="/var/containers/Bundle/Application/A/appstore.app/appstore")
        system = _app(160, "InputUI", "com.apple.InputUI")
        system.update(foregroundRunning=True, realAppName="/Applications/InputUI.app/InputUI")
        web = _web(644)
        web["foregroundRunning"] = True

        rows = process_list.apply_application_states([game, system, web], [])

        self.assertTrue(rows[0]["foregroundApplication"])
        self.assertFalse(rows[1]["foregroundApplication"])
        self.assertFalse(rows[2]["foregroundApplication"])

    def test_explicit_foreground_wins_over_background_running_notification(self) -> None:
        game = _app(639, "Game", "com.example.game")
        game.update(foregroundRunning=True, realAppName="/var/containers/Bundle/Application/A/Game.app/Game")
        background = _app(454, "OldGame", "com.example.old")
        states = [{"pid": 454, "state_description": "Running", "execName": "/var/containers/Bundle/Application/B/OldGame.app"}]
        rows = process_list.apply_application_states([game, background], states)
        self.assertTrue(rows[0]["foregroundApplication"])
        self.assertFalse(rows[1]["foregroundApplication"])

    def test_explicit_false_is_not_overridden_by_running_notification(self) -> None:
        game = _app(639, "Game", "com.example.game")
        game["foregroundRunning"] = False
        states = [{"pid": 639, "state_description": "Running", "execName": "/var/containers/Bundle/Application/A/Game.app"}]
        self.assertFalse(process_list.apply_application_states([game], states)[0]["foregroundApplication"])

    def test_multiple_explicit_foreground_apps_preserve_multitasking_evidence(self) -> None:
        apps = [_app(1, "A", "com.example.a"), _app(2, "B", "com.example.b")]
        for app in apps:
            app.update(foregroundRunning=True, realAppName="/var/containers/Bundle/Application/A/Game.app/Game")
        self.assertTrue(all(row["foregroundApplication"] for row in process_list.apply_application_states(apps, [])))

    def test_process_discovery_persists_the_canonical_sysmontap_schema(self) -> None:
        source = (ROOT / "csharp_perf_monitor" / "tools" / "ios_process_list.py").read_text(
            encoding="utf-8"
        )

        self.assertIn("save_sysmon_schema(", source)
        self.assertIn("process_attributes_cls.__dataclass_fields__", source)
        self.assertIn("system_attributes_cls.__dataclass_fields__", source)

    def test_usable_responsible_pid_wins(self) -> None:
        processes = [_app(100, "WeChat", "com.tencent.xin"), _web(200)]
        rows = [
            {"pid": 100, "coalitionID": 10},
            {"pid": 200, "responsiblePID": 100, "coalitionID": 10, "startAbsTime": 1234},
        ]

        child = process_list.enrich_processes(processes, rows)[1]

        self.assertTrue(child["ownershipVerified"])
        self.assertEqual(child["ownershipSource"], "responsible-pid")
        self.assertEqual(child["ownerPID"], 100)
        self.assertEqual(child["ownerBundleIdentifier"], "com.tencent.xin")
        self.assertEqual(child["startAbsTime"], 1234)

    def test_extensionkit_responsible_pid_uses_unique_application_coalition(self) -> None:
        processes = [_app(300, "appstoreCN", "com.apple.AppStore"), _web(301)]
        rows = [
            {"pid": 300, "coalitionID": 77},
            {"pid": 301, "responsiblePID": 1, "coalitionID": 77},
        ]

        child = process_list.enrich_processes(processes, rows)[1]

        self.assertTrue(child["ownershipVerified"])
        self.assertEqual(child["ownershipSource"], "coalition")
        self.assertEqual(child["ownerPID"], 300)
        self.assertEqual(child["ownerBundleIdentifier"], "com.apple.AppStore")

    def test_multiple_application_processes_make_coalition_ambiguous(self) -> None:
        processes = [
            _app(400, "HostA", "com.example.a"),
            _app(401, "HostB", "com.example.b"),
            _web(402),
        ]
        rows = [
            {"pid": 400, "coalitionID": 88},
            {"pid": 401, "coalitionID": 88},
            {"pid": 402, "responsiblePID": 1, "coalitionID": 88},
        ]

        child = process_list.enrich_processes(processes, rows)[2]

        self.assertFalse(child["ownershipVerified"])
        self.assertTrue(child["ownershipAmbiguous"])
        self.assertEqual(child["ownershipSource"], "ambiguous-coalition")
        self.assertEqual(child["ownerPID"], 0)

    def test_missing_sysmontap_data_does_not_guess_owner(self) -> None:
        child = process_list.enrich_processes([_web(500)], [])[0]

        self.assertFalse(child["ownershipVerified"])
        self.assertFalse(child["ownershipAmbiguous"])
        self.assertEqual(child["ownershipSource"], "unavailable")
        self.assertEqual(child["ownerBundleIdentifier"], "")

    def test_unique_running_user_application_is_foreground(self) -> None:
        processes = [
            _app(600, "WidgetRenderer_Default", "com.apple.chrono.WidgetRenderer-Default"),
            _app(700, "NativeGame", "com.example.game"),
        ]
        notifications = [
            {
                "pid": 600,
                "state_description": "Suspended",
                "execName": "/Applications/WidgetRenderer_Default.app",
            },
            {
                "pid": 700,
                "state_description": "Running",
                "execName": "/private/var/containers/Bundle/Application/UUID/NativeGame.app",
            },
        ]

        enriched = process_list.apply_application_states(processes, notifications)

        self.assertFalse(enriched[0]["foregroundApplication"])
        self.assertEqual(enriched[0]["applicationState"], "Suspended")
        self.assertTrue(enriched[1]["foregroundApplication"])
        self.assertEqual(enriched[1]["applicationState"], "Running")

    def test_multiple_running_user_applications_are_not_guessed(self) -> None:
        processes = [
            _app(800, "GameA", "com.example.a"),
            _app(801, "GameB", "com.example.b"),
        ]
        notifications = [
            {
                "pid": 800,
                "state_description": "Running",
                "execName": "/private/var/containers/Bundle/Application/A/GameA.app",
            },
            {
                "pid": 801,
                "state_description": "Running",
                "execName": "/private/var/containers/Bundle/Application/B/GameB.app",
            },
        ]

        enriched = process_list.apply_application_states(processes, notifications)

        self.assertFalse(any(process["foregroundApplication"] for process in enriched))

    def test_running_system_service_is_not_a_foreground_candidate(self) -> None:
        processes = [
            _app(900, "Family", "com.apple.family"),
            _app(901, "NativeGame", "com.example.game"),
        ]
        notifications = [
            {
                "pid": 900,
                "state_description": "Running",
                "execName": "/Applications/Family.app",
            },
            {
                "pid": 901,
                "state_description": "Running",
                "execName": "/private/var/containers/Bundle/Application/C/NativeGame.app",
            },
        ]

        enriched = process_list.apply_application_states(processes, notifications)

        self.assertFalse(enriched[0]["foregroundApplication"])
        self.assertTrue(enriched[1]["foregroundApplication"])


if __name__ == "__main__":
    unittest.main()
