"""Export local, non-musical soundscape clips and their scene positions."""
import argparse
import hashlib
import subprocess
from pathlib import Path
import json

import UnityPy
from UnityPy.classes import PPtr
from UnityPy.helpers.ResourceReader import get_resource_data
from UnityPy.helpers.TypeTreeGenerator import TypeTreeGenerator
from export_extra_routes import LEVELS


def main():
    p = argparse.ArgumentParser()
    for arg in ("data", "unity-data", "project", "decoder", "work"):
        p.add_argument("--" + arg, required=True, type=Path)
    p.add_argument("--maps", nargs="+", type=int, default=list(LEVELS))
    args = p.parse_args()
    gen = TypeTreeGenerator("2019.4.33f1")
    mono = args.unity_data / "MonoBleedingEdge/lib/mono/4.5"
    for f in [mono/"mscorlib.dll", mono/"System.dll", mono/"System.Core.dll",
              mono/"Facades/netstandard.dll", *(args.unity_data/"Managed/UnityEngine").glob("*.dll")]:
        gen.load_dll(f.read_bytes())
    gen.load_local_dll_folder(str(args.data/"Managed"))
    story = args.project / "Assets/ThirdPartyGameData/Resources/Story"
    audio = story.parent / "EnvironmentAudio"
    audio.mkdir(parents=True, exist_ok=True)
    args.work.mkdir(parents=True, exist_ok=True)
    raw = args.work / "environment.fsb"
    for number in args.maps:
        env = UnityPy.load(str(args.data / f"level{LEVELS[number]}"))
        env.typetree_generator = gen
        objects = {o.path_id: o for o in env.objects}
        transforms = {o.path_id: o.read() for o in env.objects if o.type.name in ("Transform", "RectTransform")}
        games = {o.path_id: o.read() for o in env.objects if o.type.name == "GameObject"}
        paths = {}
        def visit(tid, path):
            t = transforms[tid]; go = t.m_GameObject.m_PathID
            if not games[go].m_IsActive:
                return False
            paths[go] = path
            i = 0
            for child in t.m_Children:
                if child.m_FileID == 0 and child.m_PathID in transforms and visit(child.m_PathID, path + "/" + str(i)):
                    i += 1
            return True
        roots = sorted((games[t.m_GameObject.m_PathID].m_Name, tid) for tid, t in transforms.items()
                       if not t.m_Father.m_PathID and games[t.m_GameObject.m_PathID].m_IsActive)
        for i, (_, tid) in enumerate(roots):
            visit(tid, str(i))
        emitters = []
        for o in env.objects:
            if o.type.name != "MonoBehaviour":
                continue
            try:
                head = o.parse_monobehaviour_head()
                if head.m_GameObject.m_PathID not in paths or head.m_Script.deref_parse_as_object().m_ClassName != "Soundscape":
                    continue
                t = o.read_typetree(check_read=False)
                ref = t["clip"]
                if not ref["m_PathID"] or not t.get("isEnabled", True):
                    continue
                clip_obj = PPtr(m_FileID=ref["m_FileID"], m_PathID=ref["m_PathID"], assetsfile=o.assets_file).deref()
                clip = clip_obj.read()
                name = clip.m_Name.casefold()
                if any(x in name for x in ("voice", "narrat", "music", "song", "soundtrack")) or clip.m_Length > 60:
                    continue
                key = hashlib.sha256((clip_obj.assets_file.name + ":" + str(clip_obj.path_id)).encode()).hexdigest()[:24]
                dest = audio / (key + ".wav")
                if not dest.exists():
                    res = clip.m_Resource
                    data = (bytes(clip.m_AudioData) if clip.m_AudioData else
                            get_resource_data(res.m_Source, clip_obj.assets_file, res.m_Offset, res.m_Size))
                    if not data.startswith((b"FSB5", b"RIFF", b"OggS")):
                        raise ValueError("Unsupported sound container: " + name)
                    raw.write_bytes(data)
                    subprocess.run([str(args.decoder), "-i", "-o", str(dest), str(raw)], check=True,
                                   stdout=subprocess.PIPE, stderr=subprocess.PIPE)
                emitters.append(dict(path=paths[head.m_GameObject.m_PathID], clip=key,
                                     volume=max(0, min(1, float(t["volume"]))),
                                     pitch=max(.5, min(2, float(t["pitch"]))),
                                     distance=max(5, min(30, float(t["radius"]) * 8))))
            except (ValueError, AttributeError, OSError, KeyError, subprocess.CalledProcessError) as exc:
                print(f"Map {number}: skipped soundscape {o.path_id}: {exc}", flush=True)
        (story / f"Map{number}Environment.json").write_text(json.dumps(dict(emitters=emitters),
                                                              separators=(",", ":")), encoding="utf8")
        print(f"Map {number}: {len(emitters)} soundscapes", flush=True)


if __name__ == "__main__":
    main()
