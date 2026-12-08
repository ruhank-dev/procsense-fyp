using System;
using System.Collections;
using ProcSense.VR.Login;
using ProcSense.VR.Views;
using UnityEngine;

namespace ProcSense.VR.Flow
{
    /// <summary>
    /// The app's own sign-in screen (the one shown at start), opened again over the menu for "Sign In to Get Generated". The menu is hidden while it is open and comes back as it was; a Cancel button closes it without signing in.
    /// It adds no second login: the same prefab, the same <see cref="DemoLoginView"/> and the same <see cref="ProcSense.VR.Auth.AuthService"/>.
    /// </summary>
    public static class SignInOverlay
    {
        public const string CancelLabel = "Cancel";
        public static bool Open { get; private set; }

        public static IEnumerator Run(GameObject loginPrefab, GameObject menu, Action closed)
        {
            var camera = Camera.main;
            if (Open || loginPrefab == null || camera == null) { closed?.Invoke(); yield break; }
            Open = true;
            var screen = UnityEngine.Object.Instantiate(loginPrefab);
            var view = screen.GetComponent<DemoLoginView>();
            bool cancelled = false;
            if (view != null && view.IsReady)
            {
                bool headset = Application.platform == RuntimePlatform.Android || UnityEngine.XR.XRSettings.isDeviceActive;
                screen.AddComponent<LoginPresentation>().Configure(camera, view, headset);
                var cancel = UiKit.MakeButton(screen.transform, CancelLabel, new Vector2(24, 24), new Vector2(220, 64), 24f);
                var corner = (RectTransform)cancel.transform;
                corner.anchorMin = corner.anchorMax = corner.pivot = new Vector2(1f, 1f);   // top right: the top left is the product's logo
                corner.anchoredPosition = new Vector2(-24f, -24f);
                cancel.onClick.AddListener(() => cancelled = true);
                if (menu != null) menu.SetActive(false);
                while (!view.Completed && !cancelled) yield return null;
            }
            else Debug.LogError("The sign-in screen could not be opened.");
            UnityEngine.Object.Destroy(screen);
            if (menu != null) menu.SetActive(true);
            Open = false;
            closed?.Invoke();
        }
    }
}
