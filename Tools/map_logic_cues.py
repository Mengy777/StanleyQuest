"""Select narration used by scenes reachable through exported entity links."""
import json


def linked_cues(path):
    entities = json.loads(path.read_text(encoding="utf8"))["entities"]
    by_node = {e["node"]: e for e in entities}
    scenes = {link["target"] for e in entities for link in e["links"]
              if link["target"] in by_node and by_node[link["target"]]["kind"] == "scene"
              and link["input"] in (0, 1)}
    return {cue.casefold() for node in scenes for cue in by_node[node]["cues"]}
