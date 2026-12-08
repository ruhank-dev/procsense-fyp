using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProcSense.VR.Login;
using UnityEngine.EventSystems;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace ProcSense.VR.Boot
{
    /// <summary>
    /// Boot scene: loads Sys_Core (session, player rig and room loader) first, then the bay and the Editor simulator.
    /// Sys_Core goes first so the Session already exists when the views wake up.
    /// </summary>
    public class BootLoader : MonoBehaviour
    {
        [SerializeField] private string[] scenes = { "Sys_Core", "PatientBay" };
        [SerializeField] private string editorOnlyScene = "DevOnly";
        [SerializeField] private DemoLoginSettings loginSettings;
        [SerializeField] private GameObject loginPrefab;
        [SerializeField] private GameObject loginRigPrefab;

        /// <summary>The sign-in screen, so the menu can show it again (<see cref="ProcSense.VR.Flow.SignInOverlay"/>).</summary>
        public GameObject LoginPrefab => loginPrefab;

        public void ConfigureLogin(DemoLoginSettings settings, GameObject view, GameObject rig)
        { loginSettings = settings; loginPrefab = view; loginRigPrefab = rig; }

        /// <summary>True when the menu (MenuFlowInstaller) starts the session instead of the fixed SessionConfig case. Default: the player yes, the Editor and tests no.</summary>
        public static bool MenuStartsSession = !Application.isEditor;

        private IEnumerator Start()
        {
            ProcSense.VR.Bridge.SimulationHost.AutoStartFromConfig = !MenuStartsSession;
            if (loginSettings != null && loginSettings.ShouldShow()) yield return Login();
            var card = LoadingCard.Show("Preparing the hospital");                                    // P3-MNU-06: the boot scenes, then the rooms the room loader streams in
            for (int i = 0; i < scenes.Length; i++) yield return Load(scenes[i], p => card.Set(LoadShare * (i + p) / scenes.Length));
            if (GetComponent<ProcSense.VR.Flow.MenuFlowInstaller>() == null) gameObject.AddComponent<ProcSense.VR.Flow.MenuFlowInstaller>();   // Menu -> scenario -> Submit -> Results (P3-02)
            if (Application.isEditor && !Application.isBatchMode && ProcSense.VR.XR.EditorInputSettings.ShouldUseSimulator
                && !string.IsNullOrEmpty(editorOnlyScene)) yield return Load(editorOnlyScene);
            yield return WaitForRooms(card);
            LoadingCard.Hide();
        }

        /// <summary>Share of the bar for the boot scenes; the rest is the adjoining rooms.</summary>
        public const float LoadShare = .5f;
        /// <summary>The longest the card waits for the room loader (a broken room must not keep the card up forever).</summary>
        public const float RoomWaitSeconds = 60f;
        private static readonly string[] Rooms = { "PatientBay", "Corridor", "OT" };

        private static IEnumerator WaitForRooms(LoadingCard card)
        {
            float until = Time.unscaledTime + RoomWaitSeconds;
            while (Time.unscaledTime < until)
            {
                var loader = FindAnyObjectByType<RoomLoader>();
                if (loader == null || !loader.Busy) yield break;
                int loaded = 0;
                foreach (var room in Rooms) if (SceneManager.GetSceneByName(room).isLoaded) loaded++;
                card.Set(LoadShare + (1f - LoadShare) * loaded / Rooms.Length);
                yield return null;
            }
        }

        private IEnumerator Login()
        {
            if (loginSettings != null) DemoLoginSettings.OfflineDemoAllowed = loginSettings.AllowOfflineDemoAccount;
            if (loginPrefab == null || loginRigPrefab == null)
            {
                Debug.LogError("Login launch assets are missing; the workspace has not been started.");
                while (true) yield return null;
            }
            var shell = new GameObject("Login shell");
            shell.transform.SetParent(transform, false);
            // Register UI first; near/far interactors otherwise auto-create a second EventSystem.
            var events = new GameObject("Login EventSystem", typeof(EventSystem), typeof(XRUIInputModule));
            events.transform.SetParent(shell.transform, false);
            var rig = Instantiate(loginRigPrefab, shell.transform);
            // The launch scene has no floor. Keep physical head/hand tracking,
            // but never run the application's movement or gravity here.
            LoginPresentation.FreezeRig(rig);
            foreach (var comfort in rig.GetComponentsInChildren<ProcSense.VR.XR.ComfortPanel>(true)) comfort.enabled = false;
            bool headset = Application.platform == RuntimePlatform.Android || UnityEngine.XR.XRSettings.isDeviceActive
                || (Application.isEditor && ProcSense.VR.XR.EditorInputSettings.Mode == ProcSense.VR.XR.EditorInputSettings.InputMode.Headset);
            if (!headset)
            {
                // Desktop text fields need mouse/keyboard focus without competing XR pointers.
                events.GetComponent<XRUIInputModule>().enabled = false;
                var desktopInput = events.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
                desktopInput.AssignDefaultActions();
            }
            var camera = rig.GetComponentInChildren<Camera>();
            if (camera == null)
            {
                Debug.LogError("Login rig camera is missing; workspace remains locked.");
                while (true) yield return null;
            }
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.035f, .07f, .095f);
            var view = Instantiate(loginPrefab, shell.transform).GetComponent<DemoLoginView>();
            if (view == null || !view.IsReady)
            {
                if (view == null) Debug.LogError("Login prefab has no form; workspace remains locked.");
                while (true) yield return null;
            }
            view.gameObject.AddComponent<LoginPresentation>().Configure(camera, view, headset);
            while (!view.Completed) yield return null;
            Destroy(shell);
            // Tear down the launch rig/EventSystem before loading the application rig.
            yield return null;
        }

        private static IEnumerator Load(string scene, System.Action<float> progress = null)
        {
            if (SceneManager.GetSceneByName(scene).isLoaded) { progress?.Invoke(1f); yield break; }
            var op = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Additive);
            while (op != null && !op.isDone) { progress?.Invoke(op.progress / .9f); yield return null; }   // Unity reports 0 to 0.9 while loading
            progress?.Invoke(1f);
        }
    }
}
