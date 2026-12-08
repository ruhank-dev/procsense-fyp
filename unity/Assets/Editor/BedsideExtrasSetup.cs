using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProcSense.EditorTools
{
    /// <summary>
    /// Dresses the far side of the PatientBay bed (the monitor is on +x) with the equipment prefabs that were built but never placed: an IV pole at the head,
    /// a trolley with the glucose meter, tube rack and stethoscope, and the ECG machine at the foot. Idempotent: the group is named "Bedside extras".
    /// They are set dressing (no grab, kinematic, no shadows) until the engine has verbs for them.
    /// The bed is 0.95 m wide at x 0 and runs z 0..2, so x -0.8 clears it. Nudge in the Editor if anything looks off.
    /// </summary>
    public static class BedsideExtrasSetup
    {
        public const string Group = "Bedside extras";
        public static readonly string[] Items = { "iv_pole_pump", "ecg_machine", "glucose_meter", "specimen_tube_rack", "stethoscope" };

        [MenuItem("ProcSense/Equipment/Add bedside extras")]
        public static void Run()
        {
            var scene = EditorSceneManager.OpenScene(WorkspaceMenu.BayPath, OpenSceneMode.Single);
            var bay = Bay();
            if (bay == null) { Debug.LogError("BedsideExtrasSetup: no PatientBay with its bedside monitoring"); return; }
            if (bay.transform.Find(Group) != null) return;
            var root = new GameObject(Group).transform;
            root.SetParent(bay.transform, false);

            Spawn("iv_pole_pump", root, new Vector3(-.8f, 0, 1.6f), 90);
            Spawn("ecg_machine", root, new Vector3(-.85f, 0, .15f), 90);
            var trolley = GameObject.CreatePrimitive(PrimitiveType.Cube);
            trolley.name = "Bedside trolley";
            trolley.transform.SetParent(root, false);
            trolley.transform.localPosition = new Vector3(-.85f, .4f, .85f);
            trolley.transform.localScale = new Vector3(.45f, .8f, .55f);
            trolley.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trolley.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Equipment/M_PlasticWhite.mat");
            Spawn("glucose_meter", root, new Vector3(-.92f, .81f, .7f), 90);
            Spawn("specimen_tube_rack", root, new Vector3(-.78f, .81f, .72f), 90);
            Spawn("stethoscope", root, new Vector3(-.85f, .81f, 1.0f), 90);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("BedsideExtrasSetup: placed " + string.Join(", ", Items));
        }

        /// <summary>The bay's own object (the bed's frame): the parent of the bedside monitoring the sensor setup made. It is no longer a scene root.</summary>
        public static GameObject Bay()
        {
            var monitoring = GameObject.Find("Physical bedside monitoring");
            return monitoring != null && monitoring.transform.parent != null ? monitoring.transform.parent.gameObject : null;
        }

        private static void Spawn(string id, Transform parent, Vector3 position, float yaw)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Equipment/" + id + ".prefab");
            if (prefab == null) { Debug.LogError("BedsideExtrasSetup: no prefab " + id); return; }
            var obj = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            obj.transform.localPosition = position;
            obj.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            // Set dressing: the engine has no verb for these yet, so they must not highlight and then do nothing (P3-INT-09), must not fall, and must not cast realtime shadows (Quest budget).
            foreach (var grab in obj.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>(true)) Object.DestroyImmediate(grab);
            foreach (var body in obj.GetComponentsInChildren<Rigidbody>(true)) { body.isKinematic = true; body.useGravity = false; }
            foreach (var r in obj.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
