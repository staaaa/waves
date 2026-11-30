using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace OceanFFT.Editor
{
    public static class OceanShowcaseSetup
    {
        private const string ComputePath = "Assets/OceanFFT/Shaders/OceanFFT.compute";
        private const string MaterialPath = "Assets/OceanFFT/Materials/OceanSurface.mat";
        private const string ShaderName = "OceanFFT/OceanSurface";

        [MenuItem("Tools/Ocean/Setup Showcase Scene")]
        public static void SetupShowcaseScene()
        {
            ComputeShader compute = AssetDatabase.LoadAssetAtPath<ComputeShader>(ComputePath);
            if (compute == null)
            {
                Debug.LogError($"Missing compute shader at {ComputePath}");
                return;
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                Shader shader = Shader.Find(ShaderName);
                if (shader == null)
                {
                    Debug.LogError($"Shader '{ShaderName}' not found.");
                    return;
                }

                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, MaterialPath);
                AssetDatabase.SaveAssets();
            }

            // 1. OceanSimulation
            OceanSimulation sim = Object.FindFirstObjectByType<OceanSimulation>();
            if (sim == null)
            {
                GameObject oceanGo = new GameObject("OceanSimulation");
                sim = oceanGo.AddComponent<OceanSimulation>();
            }
            sim.SetAssets(compute, mat);
            sim.SetParameters(OceanParameters.Default);

            // 2. Camera & OceanCameraController
            Camera cam = Camera.main;
            if (cam == null)
                cam = Object.FindFirstObjectByType<Camera>();

            OceanCameraController camCtrl = null;
            if (cam != null)
            {
                cam.farClipPlane = Mathf.Max(cam.farClipPlane, 2500f);
                camCtrl = cam.GetComponent<OceanCameraController>();
                if (camCtrl == null)
                    camCtrl = cam.gameObject.AddComponent<OceanCameraController>();

                camCtrl.ResetCameraPose();
            }

            // 3. OceanShowcaseUI
            OceanShowcaseUI ui = Object.FindFirstObjectByType<OceanShowcaseUI>();
            if (ui == null)
            {
                GameObject uiGo = new GameObject("OceanShowcaseUI");
                ui = uiGo.AddComponent<OceanShowcaseUI>();
            }

            SerializedObject uiSo = new SerializedObject(ui);
            uiSo.FindProperty("oceanSimulation").objectReferenceValue = sim;
            uiSo.FindProperty("cameraController").objectReferenceValue = camCtrl;
            uiSo.ApplyModifiedPropertiesWithoutUndo();

            // 4. Directional Light angle for wave chiaroscuro
            Light[] lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            foreach (Light l in lights)
            {
                if (l.type == LightType.Directional)
                {
                    l.transform.rotation = Quaternion.Euler(32f, -35f, 0f);
                    break;
                }
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Selection.activeGameObject = sim.gameObject;
            Debug.Log("Ocean IFFT showcase scene configured.");
        }
    }
}
