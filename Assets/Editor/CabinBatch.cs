using System;
using System.IO;
using CharliesCabin;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class CabinBatch
{
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/CharliesCabin.unity");
        CabinOfflineVerification.Schedule();
        SessionState.SetBool("CabinBatch.Active", true);
        EditorApplication.isPlaying = true;
    }

    [InitializeOnLoadMethod]
    private static void Observe()
    {
        Application.logMessageReceived += (message, trace, type) =>
        {
            if (!SessionState.GetBool("CabinBatch.Active", false)) return;
            if (message.Contains("ALL OFFLINE CHECKS PASSED"))
            {
                SessionState.SetBool("CabinBatch.Active", false);
                EditorApplication.delayCall += () => EditorApplication.Exit(0);
            }
            else if (message.Contains("[Cabin Verify] FAIL") || type == LogType.Exception)
            {
                SessionState.SetBool("CabinBatch.Active", false);
                EditorApplication.delayCall += () => EditorApplication.Exit(1);
            }
        };
    }

    public static void Preview()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/CharliesCabin.unity");
        SessionState.SetBool("CabinBatch.Preview", true);
        EditorApplication.isPlaying = true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void RenderPreview()
    {
        if (!SessionState.GetBool("CabinBatch.Preview", false)) return;
        SessionState.EraseBool("CabinBatch.Preview");
        EditorApplication.delayCall += () =>
        {
            var camera = new GameObject("Preview camera").AddComponent<Camera>();
            camera.transform.position = new Vector3(.30f, 2.26f, -4.4f);
            camera.transform.LookAt(new Vector3(0, 1.18f, 1.8f));
            camera.fieldOfView = 55;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.16f, .11f, .09f);
            var target = new RenderTexture(1600, 1000, 24);
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            var pixels = new Texture2D(1600, 1000, TextureFormat.RGB24, false);
            pixels.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0);
            pixels.Apply();
            File.WriteAllBytes(Environment.GetEnvironmentVariable("CABIN_PREVIEW"), pixels.EncodeToPNG());
            camera.fieldOfView = 75;
            string handsPath = Environment.GetEnvironmentVariable("CABIN_HAND_PREVIEW");
            if (!string.IsNullOrEmpty(handsPath))
            {
                camera.transform.SetPositionAndRotation(new Vector3(0, 1.58f, -1.05f), Quaternion.Euler(34, 0, 0));
                CabinOfflineVerification.PreviewHands(camera);
                camera.Render();
                pixels.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(handsPath, pixels.EncodeToPNG());
            }
            string details = Environment.GetEnvironmentVariable("CABIN_DETAIL_PREVIEW");
            if (!string.IsNullOrEmpty(details))
            {
                Directory.CreateDirectory(details);
                foreach (Transform child in camera.transform) child.gameObject.SetActive(false);
                Capture(camera, pixels, new Vector3(0, 1.58f, -1.05f), new Vector3(-1.47f, 1.36f, -.13f), Path.Combine(details, "materials-guide.png"));
                Capture(camera, pixels, new Vector3(2.1f, 1.58f, .11f), new Vector3(2.1f, 1.22f, 1.61f), Path.Combine(details, "chair-guides.png"));
                Capture(camera, pixels, new Vector3(-3.85f, 1.58f, .48f), new Vector3(-3.61f, 1.34f, 3.37f), Path.Combine(details, "target-guide.png"));
                Capture(camera, pixels, new Vector3(4.27f, 1.58f, 2.02f), new Vector3(4.89f, 1.34f, 3.22f), Path.Combine(details, "table-guide.png"));
                Capture(camera, pixels, new Vector3(5f, 1.58f, 3.60f), new Vector3(5f, 1.90f, 4.54f), Path.Combine(details, "wall-guide.png"));
                var game = UnityEngine.Object.FindObjectOfType<CabinGame>();
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var room = typeof(CabinGame).GetField("room", flags).GetValue(game);
                room.GetType().GetMethod("SetControlMode", flags).Invoke(room, new object[] { false });
                camera.transform.SetPositionAndRotation(new Vector3(0, 1.58f, -1.05f), Quaternion.identity);
                room.GetType().GetMethod("ShowHelp", flags).Invoke(room, new object[] { camera.transform, true });
                Capture(camera, pixels, camera.transform.position, camera.transform.position + Vector3.forward, Path.Combine(details, "help-panel.png"));
                room.GetType().GetMethod("ShowHelp", flags).Invoke(room, new object[] { camera.transform, false });
                room.GetType().GetMethod("SetControlMode", flags).Invoke(room, new object[] { true });
                var down = Quaternion.Euler(30f, 0f, 0f);
                camera.transform.SetPositionAndRotation(new Vector3(2.1f, 1.58f, .11f), down);
                room.GetType().GetMethod("ShowHelp", flags).Invoke(room, new object[] { camera.transform, true });
                Capture(camera, pixels, camera.transform.position, camera.transform.position + down * Vector3.forward,
                    Path.Combine(details, "help-vr.png"));
                room.GetType().GetMethod("ShowHelp", flags).Invoke(room, new object[] { camera.transform, false });
                room.GetType().GetMethod("SetControlMode", flags).Invoke(room, new object[] { false });
                var seat = CabinOfflineVerification.PreviewSeat();
                Capture(camera, pixels, seat + new Vector3(.23f, .65f, -.62f), seat, Path.Combine(details, "seat-preview.png"));
            }
            if (Environment.GetEnvironmentVariable("CABIN_MEASURE") == "1")
                CabinOfflineVerification.MeasurePerformance();
            EditorApplication.Exit(0);
        };
    }

    private static void Capture(Camera camera, Texture2D pixels, Vector3 position, Vector3 lookAt, string path)
    {
        camera.transform.position = position;
        camera.transform.LookAt(lookAt);
        camera.Render();
        RenderTexture.active = camera.targetTexture;
        pixels.ReadPixels(new Rect(0, 0, pixels.width, pixels.height), 0, 0);
        pixels.Apply();
        File.WriteAllBytes(path, pixels.EncodeToPNG());
    }
}
