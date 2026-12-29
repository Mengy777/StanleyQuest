# Stanley 2013 avatar and office fixes

## Avatar

The local avatar uses the textured Stanley OBJ from the 2013 game entry on
[The Models Resource](https://models.spriters-resource.com/pc_computer/thestanleyparable/asset/322247/).
This is a community export. Its provenance is the site entry, not an official
developer distribution. The OBJ contains no skin weights or skeleton.

The converter aligns the OBJ with the matching stanley_ref mesh in the
locally supplied Ultra Deluxe data and transfers its weights and bone
positions. It checks vertex alignment and refuses a mismatched reference.
Geometry and color textures come from the selected OBJ archive. The local
resources are excluded from Git.

Run with Python, NumPy and UnityPy from the project root.

~~~powershell
python Tools/export_stanley_2013.py --obj "H:\path\to\stanley\stanley.obj" --reference-data "H:\path\to\The Stanley Parable Ultra Deluxe_Data" --output "Assets\ThirdPartyGameData\Resources\StanleyAvatar"
~~~

The runtime drives the skinned arms, fingers and legs from the existing
physical wrists and estimated body pose. Head-dominated triangles are omitted
in first person to keep the head out of the stereo cameras. The complete
mesh remains in the local export. Controller alignment and the appearance of
the fingers need a headset check.

## Office and surfaces

The boss office uses a four-digit keypad with visible input and retry feedback.
The first visit starts the local narration, and the correct entry opens the
secret passage. Floor overlays preserve texture alpha and use a depth bias.
The map importer preserves source world surfaces and welds near-identical
vertices while retaining UVs and normals.

The editor build checks the local avatar, keypad, boss narration and passage.
Stereo appearance and remaining seams need a headset check.
