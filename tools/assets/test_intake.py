import json
import os
import struct
import sys
import tempfile
import unittest
import zipfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import intake


def glb(triangles):
    doc = json.dumps({"accessors": [{"count": triangles * 3}], "meshes": [{"primitives": [{"indices": 0}]}]}).encode()
    doc += b" " * (-len(doc) % 4)
    return b"glTF" + struct.pack("<II", 2, 20 + len(doc)) + struct.pack("<II", len(doc), 0x4E4F534A) + doc


class Intake(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)
        self.folder = os.path.join(self.dir.name, "downloads")
        self.project = os.path.join(self.dir.name, "project")
        os.makedirs(self.folder)
        os.makedirs(self.project)
        saved = (intake.MODELS, intake.LIBRARY, intake.LEDGER, intake.ROOT)
        self.addCleanup(lambda: setattr(intake, "MODELS", saved[0]) or setattr(intake, "LIBRARY", saved[1])
                        or setattr(intake, "LEDGER", saved[2]) or setattr(intake, "ROOT", saved[3]))
        intake.MODELS = os.path.join(self.project, "Models")
        intake.LIBRARY = os.path.join(self.project, "Library")
        intake.LEDGER = os.path.join(self.project, "generated.json")
        intake.ROOT = self.project

    def put(self, name, data):
        with open(os.path.join(self.folder, name), "wb") as f:
            f.write(data)

    def verdicts(self, **kw):
        return {m["where"]: (m["verdict"], m["asset"]) for m in intake.assess(self.folder, **kw)}

    def ledger(self):
        with open(intake.LEDGER, encoding="utf-8") as f:
            return json.load(f)

    def test_names_are_matched_to_wanted_assets_the_more_specific_first(self):
        ids = intake.wanted()
        self.assertEqual("wolf", intake.match("Grey_Wolf_LowPoly.glb", ids))
        self.assertEqual("calf", intake.match("Baby_Calf.fbx", ids))
        self.assertEqual("nomad_sail_raft", intake.match("SailRaft_v2.glb", ids))
        self.assertEqual("nomad_raft", intake.match("wooden raft.obj", ids))
        self.assertEqual("scout_drone", intake.match("QuadcopterDrone.glb", ids))
        self.assertEqual("", intake.match("sports_car.glb", ids))

    def test_triangles_are_read_from_a_glb_and_heavy_or_unreadable_models_are_set_aside(self):
        self.assertEqual(1200, intake.glb_triangles(glb(1200)))
        self.assertIsNone(intake.glb_triangles(b"not a model"))
        self.put("wolf.glb", glb(900))
        self.put("cow_scan.glb", glb(intake.MAX_TRIANGLES + 1))
        self.put("sofa.glb", glb(10))
        self.put("statue.stl", b"x")
        v = self.verdicts()
        self.assertEqual(("use", "wolf"), v["wolf.glb"])
        self.assertEqual(("too heavy", "cow"), v["cow_scan.glb"])
        self.assertEqual(("extra", ""), v["sofa.glb"])
        self.assertEqual("unreadable", v["statue.stl"][0])

    def test_one_file_per_asset_fbx_before_glb_and_an_assignment_overrides_the_name(self):
        self.put("wolf.glb", glb(900))
        self.put("wolf.fbx", b"fbx")
        self.put("beast.glb", glb(50))
        v = self.verdicts(assign={"beast.glb": "raider"})
        self.assertEqual("use", v["wolf.fbx"][0])
        self.assertEqual("duplicate", v["wolf.glb"][0])
        self.assertEqual(("use", "raider"), v["beast.glb"])

    def test_import_copies_usable_matches_records_their_source_and_looks_inside_archives(self):
        self.put("wolf.glb", glb(900))
        self.put("lamp.glb", glb(20))
        with zipfile.ZipFile(os.path.join(self.folder, "Warehouse_Pack.zip"), "w") as z:
            z.writestr("model.glb", glb(300))
        self.assertEqual(0, intake.main(["import", self.folder, "--source", "Sketchfab, CC-BY 4.0"]))
        ledger = self.ledger()
        self.assertEqual({"wolf", "warehouse"}, set(ledger))
        self.assertEqual("Sketchfab, CC-BY 4.0", ledger["wolf"]["source"])
        self.assertEqual(900, ledger["wolf"]["triangles"])
        self.assertTrue(os.path.exists(os.path.join(intake.MODELS, "warehouse", "model.glb")))

        self.put("wolf.glb", glb(100))
        intake.main(["import", self.folder, "--source", "elsewhere", "--extras"])
        ledger = self.ledger()
        self.assertEqual(900, ledger["wolf"]["triangles"], "an asset that has a model is kept unless --replace")
        self.assertIn("library:lamp", ledger)


if __name__ == "__main__":
    unittest.main()
