using UnityEngine;
using UnityEngine.Rendering;

namespace OfficeQuest
{
    // The source track has an invisible collision volume. The animated prop
    // model is not part of that mesh, so supply a cabin at the track's floor.
    public sealed class MonitorElevatorCabin
    {
        private readonly Transform leftDoor, rightDoor;
        private float opening;
        public bool IsOpen => opening >= .9f;
        public bool IsClosed => opening <= .001f;
        private static Material metal, trim, light;

        public MonitorElevatorCabin(Transform train)
        {
            if (metal == null)
            {
                metal = Surface(new Color(.22f, .27f, .29f));
                trim = Surface(new Color(.09f, .12f, .13f));
                light = Surface(new Color(.65f, .75f, .68f));
            }
            // Track coordinates use local Z as up and local X as the entrance.
            Part(train, "Cabin floor", new Vector3(0, 0, -.035f), new Vector3(.94f, .96f, .07f), trim);
            Part(train, "Cabin ceiling", new Vector3(0, 0, 1.23f), new Vector3(.94f, .96f, .06f), metal);
            Part(train, "Cabin back", new Vector3(-.45f, 0, .61f), new Vector3(.06f, .96f, 1.22f), metal);
            Part(train, "Cabin left wall", new Vector3(0, -.46f, .61f), new Vector3(.90f, .05f, 1.22f), metal);
            Part(train, "Cabin right wall", new Vector3(0, .46f, .61f), new Vector3(.90f, .05f, 1.22f), metal);
            Part(train, "Ceiling light", new Vector3(0, 0, 1.19f), new Vector3(.55f, .50f, .025f), light, false);
            leftDoor = Part(train, "Left sliding door", new Vector3(.43f, -.225f, .61f),
                new Vector3(.045f, .45f, 1.22f), trim);
            rightDoor = Part(train, "Right sliding door", new Vector3(.43f, .225f, .61f),
                new Vector3(.045f, .45f, 1.22f), trim);
            // The source clip panels remain at the entrance when the prop
            // animation is unavailable. The cabin doors replace those clips.
            foreach (Transform child in train)
            {
                if (child.name != "monitorelevatordoor" && child.name != "func_brush") continue;
                foreach (var collider in child.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            }
        }

        private static Material Surface(Color color)
        {
            var material = new Material(Resources.Load<Shader>("MapSurface"));
            material.SetColor("_Color", color);
            return material;
        }

        private static Transform Part(Transform parent, string name, Vector3 position, Vector3 size,
            Material material, bool collision = true)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = size;
            part.GetComponent<Renderer>().sharedMaterial = material;
            part.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            if (!collision) part.GetComponent<Collider>().enabled = false;
            return part.transform;
        }

        public void Reset() { opening = 0; Apply(); }

        public void Tick(float dt, bool arrived)
        {
            opening = Mathf.MoveTowards(opening, arrived ? 1 : 0, Mathf.Max(0, dt) * .8f);
            Apply();
        }

        private void Apply()
        {
            leftDoor.localPosition = new Vector3(.43f, -.225f - .46f * opening, .61f);
            rightDoor.localPosition = new Vector3(.43f, .225f + .46f * opening, .61f);
        }
    }
}
