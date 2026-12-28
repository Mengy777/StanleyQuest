import json
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from map_logic_cues import linked_cues


class MapLogicCuesTests(unittest.TestCase):
    def test_only_scenes_with_start_inputs_are_selected(self):
        data = {"entities": [
            {"node": 1, "kind": "relay", "links": [
                {"target": 2, "input": 0}, {"target": 3, "input": 14},
                {"target": 99, "input": 1}, {"target": 4, "input": 1}]},
            {"node": 2, "kind": "scene", "cues": ["Intro_00"], "links": []},
            {"node": 3, "kind": "scene", "cues": ["Unused"], "links": []},
            {"node": 4, "kind": "scene", "cues": ["INTRO_00", "Choice_01"], "links": []},
        ]}
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "logic.json"
            path.write_text(json.dumps(data), encoding="utf8")
            self.assertEqual(linked_cues(path), {"intro_00", "choice_01"})


if __name__ == "__main__":
    unittest.main()
