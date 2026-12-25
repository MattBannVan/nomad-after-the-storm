import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import registry

TAXONOMY = {"functions": {"bind": {"desc": ""}, "float": {"desc": ""}}, "required_sections": ["ancient", "game_items"]}


def element(eid, functions, game_items):
    return {"id": eid, "functions": functions, "ancient": ["x"], "game_items": game_items}


class RegistryLogic(unittest.TestCase):
    def test_findings_are_rejected_for_unknown_functions_fields_and_bad_quantities(self):
        doc = {"elements": [{"id": "Bad Id", "functions": ["fly"], "sources": ["http://x"], "extra": 1}],
               "assemblies": [{"id": "raft", "output": "raft", "requires": {"cord": 0}}]}
        errors = "\n".join(registry.validate_findings(doc, TAXONOMY))
        for expected in ("snake_case", "unknown function 'fly'", "https", "unknown fields", "at least 1"):
            self.assertIn(expected, errors)
        self.assertEqual([], registry.validate_findings({"elements": [element("cord", ["bind"], ["rope"])]}, TAXONOMY))

    def test_later_findings_extend_an_element_without_duplicates(self):
        elements, _ = registry.merge(TAXONOMY, [("seed", {"elements": [element("cord", ["bind"], ["rope"])]}),
                                                ("found", {"elements": [element("cord", ["bind"], ["rope", "twine"])]})])
        self.assertEqual(["rope", "twine"], elements["cord"]["game_items"])
        self.assertEqual("found", elements["cord"]["origin"]["game_items"]["twine"])

    def test_assembly_status_follows_the_catalogue(self):
        docs = [("seed", {"elements": [element("cord", ["bind"], ["rope", "ghost"]), element("drum", ["float"], [])],
                          "assemblies": [
                              {"id": "tent", "output": "tent", "requires": {"cord:rope": 2}},
                              {"id": "net", "output": "net", "requires": {"cord": 1}},
                              {"id": "raft", "output": "raft", "requires": {"cord": 1}},
                              {"id": "buoy", "output": "tent", "requires": {"drum": 1}}]})]
        elements, assemblies = registry.merge(TAXONOMY, docs)
        problems = registry.resolve(elements, assemblies, {"rope": {}, "tent": {}, "net": {}}, {"net": ["make_net"]})
        self.assertEqual({"tent": "recipe", "net": "exists", "raft": "needs_item", "buoy": "needs_input"},
                         {k: a["status"] for k, a in assemblies.items()})
        self.assertEqual(["rope:2"], assemblies["tent"]["inputs"])
        self.assertTrue(any("ghost" in p for p in problems))
        self.assertEqual({"tent": False, "net": False, "raft": True, "buoy": False}, {k: a["needs_model"] for k, a in assemblies.items()})
        registry.resolve(elements, assemblies, {"rope": {}, "tent": {"own": True}, "net": {}}, {})
        self.assertTrue(assemblies["tent"]["needs_model"], "an item of our own pack has no art yet, though it can be made")
        missing, unprovided = registry.gaps_of(TAXONOMY, elements)
        self.assertEqual([("drum", "game_items")], missing)
        self.assertEqual([], unprovided)


class Emit(unittest.TestCase):
    def test_emitted_recipes_name_the_book_for_their_function_and_whose_method_it_was(self):
        recipes, _ = registry.emit()
        by_id = {r["id"]: r for r in recipes}
        self.assertEqual("husbandry", by_id["nomad_hide_tent"]["taughtBy"])
        self.assertIn("tipi", by_id["nomad_hide_tent"]["origin"])
        self.assertNotIn("taughtBy", by_id["nomad_torch"], "a function without a book is known from the start")
        self.assertNotIn("seed", [r.get("origin") for r in recipes])


if __name__ == "__main__":
    unittest.main()
