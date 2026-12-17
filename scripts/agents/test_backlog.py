import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import backlog


def package(pid, depends=(), status="ready", agent="copilot"):
    return {"id": pid, "title": pid, "agent": agent, "layer": "sim", "status": status, "depends": list(depends), "goal": "", "scope": [], "verify": []}


class BacklogRules(unittest.TestCase):
    def test_cycles_unknown_dependencies_and_agents_are_reported(self):
        b = {"agents": {"copilot": ""}, "packages": [package("A", ["B"]), package("B", ["A"]), package("C", ["Z"], agent="nobody")]}
        found = "\n".join(backlog.problems(b))
        for expected in ("dependency cycle", "unknown Z", "unknown agent 'nobody'"):
            self.assertIn(expected, found)

    def test_a_package_starts_only_when_its_dependencies_are_done(self):
        b = {"agents": {"copilot": ""}, "packages": [package("A", status="done"), package("B", ["A"]), package("C", ["B"])]}
        self.assertEqual(["B"], [p["id"] for p in backlog.startable(b)])

    def test_the_shipped_backlog_is_valid_and_every_prompt_renders_completely(self):
        b = backlog.load()
        self.assertEqual([], backlog.problems(b))
        for p in b["packages"]:
            self.assertNotIn("{{", backlog.render(b, p))


if __name__ == "__main__":
    unittest.main()
